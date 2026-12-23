using System;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Execution;

namespace OpenLab4All.Foundation.Data.SqlServer
{
  /// <summary>Runs Foundation.Data commands against SQL Server with Microsoft.Data.SqlClient.</summary>
  /// <remarks>
  /// Each standalone operation creates and disposes its own connection. Use the transaction returned by
  /// <see cref="TransactionalDbDataAccess.BeginTransaction(System.Data.IsolationLevel)"/> for commands that must share a session.
  /// Check the result before reading its data. Pass cancellation tokens to asynchronous calls and await completion.
  /// </remarks>
  public sealed class SqlDataAccess : TransactionalDbDataAccess
  {
    private readonly string _connectionString;

    /// <summary>Captures a SqlClient connection string without opening a connection.</summary>
    /// <param name="connectionString">A nonempty connection string supplied by the application. It can contain credentials.</param>
    /// <exception cref="ArgumentException">The string is null, blank, empty after parsing or invalid for SqlClient.</exception>
    public SqlDataAccess(string connectionString)
    {
      if (string.IsNullOrWhiteSpace(connectionString))
        throw new ArgumentException("A SQL Server connection string is required.", nameof(connectionString));

      _connectionString = new SqlConnectionStringBuilder(connectionString).ConnectionString;
      if (_connectionString.Length == 0)
        throw new ArgumentException("A SQL Server connection string is required.", nameof(connectionString));
    }

    /// <summary>Captures the current settings of a Microsoft.Data.SqlClient provider.</summary>
    /// <param name="connectionString">Settings whose <see cref="IConnectionString.ProviderName"/> matches Microsoft.Data.SqlClient, ignoring case.</param>
    /// <remarks>Later changes to the settings do not affect this instance.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="connectionString"/> is null.</exception>
    /// <exception cref="NotSupportedException">The settings identify another provider.</exception>
    /// <exception cref="ArgumentException">The settings produce an empty or invalid SqlClient connection string.</exception>
    public SqlDataAccess(IConnectionString connectionString)
      : this(GetConnectionString(connectionString))
    {
    }

    /// <summary>Creates a closed connection that adapts SqlClient command cancellation for Foundation.Data.</summary>
    /// <returns>A new connection owned by the executor or its transaction.</returns>
    protected override DbConnection CreateConnection() => new SqlExecutionConnection(_connectionString);

    /// <summary>Creates a SQL Server parameter for a text command or stored procedure.</summary>
    /// <returns>A new <see cref="SqlParameter"/> without an owning command.</returns>
    /// <remarks>Read output values after execution finishes. Allocate separate parameters for concurrent commands.</remarks>
    public override DbParameter CreateParameter() => new SqlParameter();

    private static string GetConnectionString(IConnectionString connectionString)
    {
      if (connectionString == null)
        throw new ArgumentNullException(nameof(connectionString), "Connection settings are required.");

      if (!string.Equals(connectionString.ProviderName, SqlServerConnectionString.Provider, StringComparison.OrdinalIgnoreCase))
        throw new NotSupportedException("The connection settings must use Microsoft.Data.SqlClient.");

      return connectionString.Build();
    }
  }
}
