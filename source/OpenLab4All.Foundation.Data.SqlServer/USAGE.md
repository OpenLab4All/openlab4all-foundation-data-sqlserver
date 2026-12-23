# Integrating OpenLab4All.Foundation.Data.SqlServer 2.x

**English** · [Español](USAGE.es.md) · [Installation and quick start](README.md)

Use `SqlDataAccess` at the boundary between your application and SQL Server. It implements the Foundation.Data 2 interfaces and uses Microsoft.Data.SqlClient 8. The adapter targets .NET Standard 2.1. The examples use a .NET 10 project with nullable analysis enabled.

## Prepare the examples

Place these imports at the top of a C# file and the methods below inside a service class. The application supplies the connection settings and cancellation token. The [quick start](README.md) works without any sample objects.

```csharp
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Core;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Conversion;
using OpenLab4All.Foundation.Data.Extensions;
using OpenLab4All.Foundation.Data.Mapping;
using OpenLab4All.Foundation.Data.SqlServer;
```

The database examples use the contracts in [Setup.sql](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Setup.sql). The repository tests create `ol4a_tests.Stock`, `ol4a_tests.Writes` and three procedures in a dedicated empty database, then remove them during cleanup. See [running the integration tests](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/README.md). To adapt the methods to an application, use its schema, procedure signatures and result types. Run the write examples only on disposable data with fresh IDs.

## Create the provider

```csharp
public static SqlDataAccess CreateAccess(string raw)
{
  var settings = SqlServerConnectionString.Parse(raw);
  settings.ApplicationName = "Inventory";
  settings.ConnectTimeoutSeconds = 15;
  settings.CommandTimeoutSeconds = 30;
  return new SqlDataAccess(settings);
}

public static SqlDataAccess CreateIntegrated(string server, string database)
{
  var settings = new SqlServerConnectionString()
    .WithServer(server)
    .WithDatabase(database)
    .WithIntegratedSecurity();
  return new SqlDataAccess(settings);
}
```

- `new SqlDataAccess(raw)` accepts a native SqlClient connection string. Use `Parse` when you need to change selected options while retaining other driver keys. Omitted options follow SqlClient defaults.
- `new SqlServerConnectionString()` starts with `(local)`, `master`, application name `OpenLab4All`, mandatory encryption and certificate validation. Always choose the intended database. The integration fixture rejects system databases.
- Fluent methods mutate the same settings object. `SqlDataAccess` validates and captures its settings once. Construct another instance after changing credentials or the database. The `IConnectionString` constructor expects provider name `Microsoft.Data.SqlClient`.
- Construction opens no connection. Use `await db.TestConnectionAsync(token)` for a connectivity check. It cannot guarantee access to a particular table or procedure.

### Authentication and diagnostics

Call `WithIntegratedSecurity()` to clear stored SQL credentials and use integrated authentication. For SQL authentication, call `WithCredentials(user, password)` with values supplied by the application's secret store. It selects `SqlPassword` and disables integrated security. Switching to an incompatible authentication mode clears stored credentials.

`Build()` can include the password. Use `BuildRedacted()` or `GetKeyValues()` for limited diagnostics. They expose only selected, explicitly configured options such as pooling, timeouts, encryption and integrated security. Keep raw exceptions, parameter values, server details and full connection strings out of user messages.

Keep certificate validation enabled. `HostNameInCertificate` specifies the expected certificate name if the connection endpoint differs. With mandatory encryption, `TrustServerCertificate=true` skips identity verification. Reserve that override for an isolated test when appropriate. See [SqlClient encryption and certificate validation](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation).

### Connection lifetime and timeouts

| Setting or scope | Behavior |
|---|---|
| `Pooling`, `MinPoolSize`, `MaxPoolSize` | SqlClient supplies the defaults. Standalone operations acquire and release their own connections. |
| `ConnectTimeoutSeconds` | Time allowed to obtain a connection. |
| `CommandTimeoutSeconds` | Driver default for commands created from the connection. |
| `commandTimeoutSeconds` on `DataCommand` | `null` preserves the connection default. Zero requests no timeout. A negative value is invalid. |
| Local transaction | All operations on the transaction share a session until disposal. Execute them sequentially. |

## Select a contract and check the result

| Service needs | Inject | Common operations |
|---|---|---|
| Queries and writes | `IDataAccess` | `CreateParameter`, `TestConnectionAsync`, `ExecuteDataSetAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`, `ExecuteScalarOptionalAsync` |
| A live reader | `IDataReaderAccess` | `ExecuteReaderAsync` |
| A local transaction | `ITransactionalDataAccess` | `BeginTransactionAsync` with or without an isolation level |
| Work in an open transaction | `IDataTransaction` | `IDataAccess` operations, `CommitAsync`, `RollbackAsync` and disposal |

The provider also exposes synchronous methods. Check `Success` before reading `Data`. `Info` (1) and `Warning` (2) indicate success. Surface the warning message. `Error` (3) and `Critical` (4) indicate failure. When converting a result, preserve its severity, message and original exception.

## Bind parameters and read one value

Use `DataCommand.Procedure` with the schema-qualified procedure name or `DataCommand.Text` with fixed SQL. Bind values using the executing provider. Keep table names, column names and sort directions under application control.

```csharp
public static async Task ShowQuantityAsync(IDataAccess db, int id, CancellationToken token)
{
  var command = DataCommand.Procedure("ol4a_tests.ReadQuantity",
    new[] { db.CreateParameter("@Id", DbType.Int32, id) });
  var result = await db.ExecuteScalarOptionalAsync<int>(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);

  var quantity = result.Data;
  Console.WriteLine(quantity.State switch
  {
    ScalarState.NoRow => "Item not found.",
    ScalarState.DbNull => "Quantity unknown.",
    _ => $"Quantity = {quantity.Value}"
  });
}
```

| Example ID | `ScalarState` | Meaning |
|---|---|---|
| `1` | `Value` | Quantity is zero. |
| `2` | `DbNull` | The row exists and the first cell is SQL NULL. |
| `3` | `Value` | Quantity is seven. |
| `999` | `NoRow` | No item matched. |

Access `Value` only when `HasValue` is true. Use `ExecuteScalarAsync<T>` for a required value. Both absence states yield a failed result for that operation, even for a nullable target. A conversion failure also produces a failed result.

### SQL Server types and ownership

The `CreateParameter` extension maps a null input to `DBNull.Value`. Match SQL types, lengths, precision and scale. For a SQL Server-specific property, request a native `SqlParameter` from `SqlDataAccess`.

```csharp
public static SqlParameter CreateTimestamp(SqlDataAccess db, DateTime value)
{
  var parameter = (SqlParameter)db.CreateParameter();
  parameter.ParameterName = "@RecordedAt";
  parameter.SqlDbType = SqlDbType.DateTime2;
  parameter.Scale = 7;
  parameter.Value = value;
  return parameter;
}
```

`DataCommand` copies the parameter sequence and retains the parameter objects. Create fresh objects for concurrent calls. The executor detaches parameters when a command finishes. Read output parameters only after awaiting the operation.

## Read multiple result sets

```csharp
public static async Task ShowStockAsync(IDataAccess db, int minimumId, CancellationToken token)
{
  var status = db.CreateParameter("@status", DbType.Int32,
    direction: ParameterDirection.ReturnValue);
  var total = db.CreateParameter("@Total", DbType.Int32,
    direction: ParameterDirection.Output);
  var command = DataCommand.Procedure("ol4a_tests.ReadStock", new[]
  {
    status, db.CreateParameter("@MinimumId", DbType.Int32, minimumId), total
  });

  var result = await db.ExecuteDataSetAsync(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);

  using var data = result.Data ?? throw new DataException("Expected a data set.");
  var ids = DataSetMapper.MapList(data, row => row.Field<int>("Id"));
  var amount = DataSetMapper.MapSingle(data, "Table2", row => row.Field<decimal?>("TotalAmount"));
  Console.WriteLine($"IDs = {string.Join(", ", ids)}");
  Console.WriteLine($"Rows = {total.Value}, amount = {amount}, status = {status.Value}");
}
```

For `minimumId = 1`, the procedure returns these tables in order.

| Table | Contents |
|---|---|
| `Table` | Three stock rows with IDs 1, 2 and 3. |
| `Table1` | No rows. The `Id` and `Label` columns are still present. |
| `Table2` | One row. `TotalAmount` is 123456793.3626 and becomes SQL NULL if no items match. |
| `Table3` | One row with `Items = 3` and `Marker = "last"`. |

The output parameter `@Total` is 3 and the procedure return code is 27. Neither is the affected row count. A result without columns contributes no table. Dispose the returned `DataSet` after use.

Use the mapping extension to return application data directly. It invokes the mapper only on success and converts mapping exceptions to failed results. A direct call to `DataSetMapper` can throw on a missing table, an unexpected row count or a mismatched column type.

```csharp
public static Task<Result<List<int>>> ReadIdsAsync(IDataAccess db, CancellationToken token)
{
  var query = DataCommand.Text("SELECT Id FROM ol4a_tests.Stock ORDER BY Id");
  return db.ExecuteDataSetAsync(query,
    data => DataSetMapper.MapList(data, row => row.Field<int>("Id")), token);
}
```

## Process a live reader

```csharp
public static Task<Result<decimal>> SumAsync(IDataReaderAccess db, CancellationToken token)
{
  var query = DataCommand.Text("SELECT Amount FROM ol4a_tests.Stock");
  return db.ExecuteReaderAsync(query, async (reader, ct) =>
  {
    int column = reader.GetOrdinal("Amount");
    decimal sum = 0m;
    while (await reader.ReadAsync(ct))
      sum += reader.GetDecimal(column);
    return sum;
  }, token);
}
```

Use the supplied callback token for `ReadAsync` and `NextResultAsync`. Consume additional results before leaving the callback. The executor closes the reader even on early return or an exception. Return materialized values instead of a reader or a lazy sequence that depends on it.

## Write with input/output parameters

```csharp
public static async Task RecordAsync(IDataAccess db, int id, string note, CancellationToken token)
{
  if (note.Length > 100)
    throw new ArgumentOutOfRangeException(nameof(note));

  var amount = db.CreateParameter("@Amount", DbType.Decimal, 12.3456m,
    ParameterDirection.InputOutput, precision: 19, scale: 4);
  var echo = db.CreateParameter("@Echo", DbType.String,
    direction: ParameterDirection.Output, size: 100);
  var status = db.CreateParameter("@status", DbType.Int32,
    direction: ParameterDirection.ReturnValue);
  var command = DataCommand.Procedure("ol4a_tests.RecordWrite", new[]
  {
    status, db.CreateParameter("@Id", DbType.Int32, id),
    db.CreateParameter("@Note", DbType.String, note, size: 100), amount, echo
  });
  var result = await db.ExecuteNonQueryAsync(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);
  Console.WriteLine($"Count = {result.Data}, amount = {amount.Value}, status = {status.Value}");
}
```

The procedure increments `@Amount` by 0.0101 and stores 12.3557. It copies the note to `@Echo` and returns 31. With `SET NOCOUNT ON`, the reported count is −1. A successful update can also affect zero rows. Use an output value or a documented row-count contract to decide whether the business operation succeeded.

## Group writes in a local transaction

```csharp
public static async Task<Result> SavePairAsync(ITransactionalDataAccess db,
  int firstId, int secondId, CancellationToken token)
{
  var started = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
  if (!started.Success)
    return Result.Fail(started.Message, started.Severity, started.Error);

  await using var tx = started.Data ?? throw new InvalidOperationException("Missing transaction.");
  if (started.Severity == eResultSeverity.Warning)
    Console.WriteLine(started.Message);

  foreach (var id in new[] { firstId, secondId })
  {
    var insert = DataCommand.Text(
      "INSERT ol4a_tests.Writes (Id, Note) VALUES (@id, @note)",
      new[]
      {
        tx.CreateParameter("@id", DbType.Int32, id),
        tx.CreateParameter("@note", DbType.String, "Pair", size: 100)
      });
    var write = await tx.ExecuteNonQueryAsync(insert, token);
    if (!write.Success)
      return Result.Fail(write.Message, write.Severity, write.Error);
    if (write.Severity == eResultSeverity.Warning)
      Console.WriteLine(write.Message);
    if (write.Data != 1)
      return Result.Fail("Expected exactly one inserted row.");
  }

  return await tx.CommitAsync(token);
}
```

This example requires one affected row for each direct insert. If the second insert fails, leaving the method disposes the pending transaction and rolls back the first insert. Call `RollbackAsync` explicitly when you need to check its result. Disposal itself can throw.

Run every related command on `tx`. A call through the original provider opens a separate connection. The overload without an isolation level uses `IsolationLevel.Unspecified`. SQL Server must already allow snapshot isolation before a snapshot transaction accesses user tables.

Check the result of `CommitAsync`. After a completion request reaches the transaction, further commands and completion attempts are rejected. If a timeout or cancellation leaves the outcome uncertain, verify the persisted state before retrying.

## Distinguish errors, timeouts and cancellation

- Invalid settings or command arguments can throw before execution. SQL errors normally produce a failed result. Inspect `result.Error is SqlException sql` and `sql.Number` in trusted diagnostics. A command timeout typically has number `-2`.
- Pass the caller's token through each asynchronous operation. Let `OperationCanceledException` propagate when cancellation is requested. SqlClient 8 can report an interrupted batch as client errors. The adapter recognizes that pattern only with a canceled token. Server errors and timeouts keep their original exceptions.
- Canceling a batch can leave earlier statements committed. Use a transaction if the writes must succeed or fail together. Never automatically repeat a write after an uncertain response.

## Find this guide from another project

Run `dotnet nuget locals global-packages --list`. Open `openlab4all.foundation.data.sqlserver/<version>/USAGE.md` under that directory. Both README and USAGE language pairs are in the package root. The XML file in `lib/netstandard2.1/` provides IntelliSense separately from the DLL. The consuming project controls copying that file to its output.

For a coding agent, add this instruction to the consuming project's `AGENTS.md`.

> Before using OpenLab4All.Foundation.Data.SqlServer, read USAGE.md in the installed package. Follow its guidance for connection settings, parameter ownership, result handling, cancellation and transaction completion.
