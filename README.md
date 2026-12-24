# OpenLab4All.Foundation.Data.SqlServer

**English** · [Español](README.es.md)

Run SQL Server queries, stored procedures and local transactions through the interfaces in `OpenLab4All.Foundation.Data` 2.x. `SqlDataAccess` uses Microsoft.Data.SqlClient 8. The library targets **.NET Standard 2.1**. Use **.NET 10 or later** for modern .NET applications with this driver.

- [Install the package and run a parameterized query](source/OpenLab4All.Foundation.Data.SqlServer/README.md)
- [Configure connections, read results and handle cancellation](source/OpenLab4All.Foundation.Data.SqlServer/USAGE.md)
- [Explore the unit and integration tests](source/OpenLab4All.Foundation.Data.SqlServer.Tests)

## Build and run unit tests

From the repository root, use an SDK that supports .NET 10. The filter runs the unit tests even if you have configured an integration server.

```sh
dotnet build source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release
dotnet test source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release --no-build --filter "Category!=SqlServerIntegration"
```

The build creates a local NuGet package in `source/OpenLab4All.Foundation.Data.SqlServer/bin/Release/`. The DLL and its IntelliSense XML file are in `netstandard2.1/` below that directory.

## Package version

The build uses the local date and a revision, in the form `2.yy.Mdd.revision`. For example, the first build on December 23, 2026 is `2.26.1223.1`. The month has no leading zero and the day always has two digits. The revision defaults to `1`. For another release on the same date, pass `-p:ReleaseRevision=2` to the build and publish commands. Use the same revision for both commands.

## Run the SQL Server tests

1. Provide an **existing, empty user database** reserved for tests. The login needs permission to connect, create a schema, create and use tables and procedures, and remove those objects.
2. Copy [SqlServer.example.config](source/OpenLab4All.Foundation.Data.SqlServer.Tests/SqlServer.example.config) to `SqlServer.local.config` beside the test project. Edit the copy. Git ignores it. The example uses integrated authentication and requires a trusted server certificate.
3. Build the solution and run all tests in Visual Studio's Test Explorer, or run the command below after the Release build.

```xml
<?xml version="1.0" encoding="utf-8"?>
<sqlServerTests connectionString="Server=localhost;Database=OpenLab4AllTests;Integrated Security=True;Encrypt=True;TrustServerCertificate=False" />
```

```sh
dotnet test source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release --no-build
```

Without local or external configuration, the integration tests are skipped. To select only those tests, add `--filter "Category=SqlServerIntegration"`. An application using the NuGet package supplies its own connection settings.

### What changes in the database

The fixture checks the target before running [Setup.sql](source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Setup.sql). It rejects system databases, existing user objects and an existing `ol4a_tests` schema. It creates that schema, two tables, sample rows and three procedures. [Cleanup.sql](source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Cleanup.sql) removes only the fixture objects after their identities have been checked, including after a test failure. The fixture leaves the database and its isolation settings in place.

Use a separate database per concurrent run. After a forced stop, inspect any remaining objects before running again. The fixture refuses to take ownership of a previous run's schema.

### External configuration

| Variable | Behavior |
|---|---|
| `OL4A_SQLSERVER_TEST_FILE` | Path to an XML file with a root `connectionString` attribute or to a plain connection string file. Takes precedence over the local file. |
| `OL4A_SQLSERVER_TEST_DATABASE` | Overrides the initial catalog only when the external file is selected. |
| `OL4A_SQLSERVER_TEST_TRUST_CERTIFICATE` | A Boolean override for the test process. Keep certificate validation enabled by default. |

### Troubleshooting

- **Skipped tests**. Check the filename and location. Rebuild and refresh Test Explorer after adding the local file.
- **Setup failed**. Check the external file override, XML escaping, server, initial catalog and permissions. `master` is never a test target. The fixture does not create a database.
- **Untrusted certificate**. Use a certificate trusted by the client with a matching server name. Temporarily setting `TrustServerCertificate=True` with mandatory encryption in an isolated test bypasses server identity verification. See [Microsoft's certificate guidance](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation).
- **Cleanup failed**. Inspect the reserved schema and object identities. Never clear an unrelated database to make a test pass.

[Apache License 2.0](LICENSE)
