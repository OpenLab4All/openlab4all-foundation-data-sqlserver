# Working on OpenLab4All.Foundation.Data.SqlServer

## Scope

- Read the [integration guide](source/OpenLab4All.Foundation.Data.SqlServer/USAGE.md) and [relevant tests](source/OpenLab4All.Foundation.Data.SqlServer.Tests) before changing a contract. Work in this independent SQL Server repository. Preserve local edits, two-space C# indentation and existing encodings.
- The library targets .NET Standard 2.1 with nullable analysis. Tests target .NET 10. Consume Foundation.Data 2 and Microsoft.Data.SqlClient 8 through NuGet. Keep SQL Server behavior in this adapter.

## Provider contracts

- Capture settings when constructing `SqlDataAccess`. Preserve native SqlClient options. Keep connection strings, credentials, parameter values and raw exceptions out of public diagnostics.
- Standalone commands own their connections. Transactions share one session. Preserve parameter instances, output values, type metadata, table order and the affected row count, including 0 and -1.
- Check `Success` before reading `Data`. Preserve severity, message and exception. Keep missing rows, SQL NULL and zero distinct. Propagate requested cancellation with the caller's token. Preserve timeouts and server errors even if the token is canceled late.
- Do not retry writes or transaction completion automatically. Check the commit result and reconcile uncertain outcomes before repeating an operation.

## Documentation and verification

- Write XML comments and library messages in English. Keep English and Spanish README and USAGE pairs equivalent, with matching code examples. Use relative repository links and absolute GitHub links in the package READMEs.
- Follow the [build and test instructions](README.md). Use the unit filter for an offline run. Run integration tests only on a designated empty database. Keep `SqlServer.local.config` out of Git and never print its contents.
- Keep setup and cleanup scripts in the test project. Check object ownership before cleanup. Do not change database options or use a system database for fixtures.
- Verify the local package includes both README and USAGE pairs, the icon, DLL and IntelliSense XML. Compile examples against the package. Report skipped tests separately. Publishing requires a separate request.
