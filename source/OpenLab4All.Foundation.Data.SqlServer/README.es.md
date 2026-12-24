# OpenLab4All.Foundation.Data.SqlServer

[English](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/README.md) · **Español** · [Guía de integración](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/USAGE.es.md)

Utiliza SQL Server mediante Foundation.Data 2.x. `SqlDataAccess` ejecuta SQL parametrizado y procedimientos almacenados, devuelve resultados de Core y admite lectores de datos y transacciones locales. `SqlServerConnectionString` configura el controlador.

La biblioteca tiene como destino **.NET Standard 2.1**. En aplicaciones modernas de .NET, [Microsoft.Data.SqlClient 8](https://www.nuget.org/packages/Microsoft.Data.SqlClient/8.0.0) requiere **.NET 10 o posterior**. Comprueba la versión del entorno de ejecución de la aplicación que abre la conexión.

## Instalación

Ejecuta este comando desde el directorio de la aplicación con un origen de paquetes que contenga el proveedor. Reemplaza la versión del ejemplo por la versión 2.x que elijas.

```sh
dotnet add package OpenLab4All.Foundation.Data.SqlServer --version 2.26.1223.1
```

Para una compilación local, agrega la carpeta que contiene el `.nupkg` generado a tus orígenes de paquetes. Mantén disponible NuGet.org o un origen equivalente para las dependencias, entre ellas `OpenLab4All.Foundation.Data` 2.26.1223.1 y `Microsoft.Data.SqlClient` 8.0.0.

## Inicio rápido

Define `APP_SQLSERVER_CONNECTION` en el entorno de una aplicación de consola .NET 10. Proporciona una cadena de conexión a una base de datos accesible para la aplicación. Este ejemplo lee un valor calculado sin crear tablas. Si la ejecución tiene éxito, imprime `42`.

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

La aplicación elige el origen de la configuración. La configuración local del proyecto de pruebas solo se aplica a las pruebas del repositorio. Evita mostrar la cadena de conexión completa y los detalles de las excepciones a los usuarios.

## Elegir una operación

| Tarea | API |
|---|---|
| Construir la configuración o conservar opciones nativas | `SqlServerConnectionString`, `Parse` |
| Comprobar la conexión | `TestConnectionAsync` |
| Vincular parámetros de entrada, salida o retorno | `CreateParameter`, `DataCommand.Procedure` |
| Leer un valor o distinguir NULL de SQL de la ausencia de filas | `ExecuteScalarAsync<T>`, `ExecuteScalarOptionalAsync<T>` |
| Cargar y mapear tablas en orden | `ExecuteDataSetAsync`, `DataSetMapper` |
| Procesar un lector de datos abierto | `IDataReaderAccess.ExecuteReaderAsync` |
| Escribir y revisar el recuento de filas informado | `ExecuteNonQueryAsync` |
| Compartir una sesión entre varios comandos | `ITransactionalDataAccess.BeginTransactionAsync` |

Existen versiones síncronas. Comprueba `Success` antes de leer `Data`. Pasa el token del llamador a las operaciones asíncronas. La [guía de integración](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/source/OpenLab4All.Foundation.Data.SqlServer/USAGE.es.md) explica la finalización de transacciones, la cancelación, los parámetros de salida y el diagnóstico.

## Documentación y licencia

Los enlaces a la documentación apuntan a la etiqueta `v2.26.1223.1`. El paquete instalado contiene las versiones en inglés y español de README y USAGE en su raíz y un archivo XML independiente junto a la DLL para IntelliSense.

[Código fuente](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver) · [Compilación y pruebas](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/v2.26.1223.1/README.es.md) · [Licencia Apache 2.0](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/LICENSE)
