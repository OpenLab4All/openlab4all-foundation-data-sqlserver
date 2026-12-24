# OpenLab4All.Foundation.Data.SqlServer

**English** · [Español](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/README.es.md) · [Integration guide](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/USAGE.md)

Use SQL Server through Foundation.Data 2.x. `SqlDataAccess` executes parameterized SQL and stored procedures, returns Core results and supports live readers and local transactions. `SqlServerConnectionString` configures the driver.

The library targets **.NET Standard 2.1**. For modern .NET applications, [Microsoft.Data.SqlClient 8](https://www.nuget.org/packages/Microsoft.Data.SqlClient/8.0.0) requires **.NET 10 or later**. Check the runtime of the application that opens the connection.

## Install

Run this command from the application directory with a package source that contains the provider. Replace the example version with your chosen 2.x version.

```sh
dotnet add package OpenLab4All.Foundation.Data.SqlServer --version 2.26.1223.1
```

For a local build, add the folder containing the generated `.nupkg` to your package sources. Keep NuGet.org or an equivalent feed available for dependencies, including `OpenLab4All.Foundation.Data` 2.26.1223.1 and `Microsoft.Data.SqlClient` 8.0.0.

## Quick start

Set `APP_SQLSERVER_CONNECTION` in the environment of a .NET 10 console application. Supply a connection string for a database the application can access. This example reads one calculated value without creating tables. A successful run prints `42`.

```csharp
using System;
using System.Data;
using OpenLab4All.Foundation.Core;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;
using OpenLab4All.Foundation.Data.SqlServer;

var raw = Environment.GetEnvironmentVariable("APP_SQLSERVER_CONNECTION")
  ?? throw new InvalidOperationException("Set APP_SQLSERVER_CONNECTION.");

var db = new SqlDataAccess(raw);
var query = DataCommand.Text("SELECT @quantity * 2",
  new[] { db.CreateParameter("@quantity", DbType.Int32, 21) },
  commandTimeoutSeconds: 10);

var result = await db.ExecuteScalarAsync<int>(query);
if (!result.Success)
{
  Console.Error.WriteLine(result.Message);
  return;
}

if (result.Severity == eResultSeverity.Warning)
  Console.WriteLine(result.Message);
Console.WriteLine(result.Data);
```

The application chooses the configuration source. The test project's local configuration applies only to the repository tests. Keep the full connection string and exception details out of user messages.

## Choose an operation

| Task | API |
|---|---|
| Build settings or preserve native options | `SqlServerConnectionString`, `Parse` |
| Check connectivity | `TestConnectionAsync` |
| Bind input, output or return values | `CreateParameter`, `DataCommand.Procedure` |
| Read one value or distinguish SQL NULL from no row | `ExecuteScalarAsync<T>`, `ExecuteScalarOptionalAsync<T>` |
| Load and map ordered tables | `ExecuteDataSetAsync`, `DataSetMapper` |
| Process a live reader | `IDataReaderAccess.ExecuteReaderAsync` |
| Write and inspect the reported row count | `ExecuteNonQueryAsync` |
| Share one session across commands | `ITransactionalDataAccess.BeginTransactionAsync` |

Synchronous counterparts are available. Check `Success` before reading `Data`. Pass the caller's token to asynchronous operations. The [integration guide](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/USAGE.md) covers transaction completion, cancellation, output parameters and diagnostics.

## Documentation and license

The documentation links point to tag `v2.26.1223.1`. The installed package contains both README and USAGE language pairs at its root and a separate IntelliSense XML file beside the DLL.

[Source](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver) · [Build and test](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/README.md) · [Apache License 2.0](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/LICENSE)
