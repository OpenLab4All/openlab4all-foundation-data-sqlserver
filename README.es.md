# OpenLab4All.Foundation.Data.SqlServer

[English](README.md) · **Español**

Ejecuta consultas, procedimientos almacenados y transacciones locales de SQL Server mediante las interfaces de `OpenLab4All.Foundation.Data` 2.x. `SqlDataAccess` usa Microsoft.Data.SqlClient 8. La biblioteca tiene como destino **.NET Standard 2.1**. Para aplicaciones modernas con este controlador utiliza **.NET 10 o posterior**.

- [Instalar el paquete y ejecutar una consulta parametrizada](source/OpenLab4All.Foundation.Data.SqlServer/README.es.md)
- [Configurar conexiones, leer resultados y manejar la cancelación](source/OpenLab4All.Foundation.Data.SqlServer/USAGE.es.md)
- [Consultar las pruebas unitarias y de integración](source/OpenLab4All.Foundation.Data.SqlServer.Tests)

## Compilar y ejecutar las pruebas unitarias

Desde la raíz del repositorio, utiliza un SDK compatible con .NET 10. El filtro ejecuta las pruebas unitarias incluso si ya configuraste un servidor de integración.

```sh
dotnet build source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release
dotnet test source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release --no-build --filter "Category!=SqlServerIntegration"
```

La compilación genera un paquete NuGet local en `source/OpenLab4All.Foundation.Data.SqlServer/bin/Release/`. La DLL y su archivo XML para IntelliSense se encuentran en el subdirectorio `netstandard2.1/`.

## Versión del paquete

La compilación utiliza la fecha local y una revisión con el formato `2.yy.Mdd.revisión`. Por ejemplo, la primera compilación del 23 de diciembre de 2026 genera `2.26.1223.1`. El mes se escribe sin cero inicial y el día siempre tiene dos dígitos. La revisión predeterminada es `1`. Para otra publicación en la misma fecha, agrega `-p:ReleaseRevision=2` a los comandos de compilación y publicación. Usa la misma revisión en ambos comandos.

## Ejecutar las pruebas de SQL Server

1. Prepara una **base de datos de usuario existente y vacía**, dedicada a las pruebas. La cuenta necesita permisos para conectarse, crear un esquema, crear y utilizar tablas y procedimientos, y eliminar esos objetos.
2. Copia [SqlServer.example.config](source/OpenLab4All.Foundation.Data.SqlServer.Tests/SqlServer.example.config) como `SqlServer.local.config` junto al proyecto de pruebas. Edita la copia. Git la ignora. El ejemplo usa autenticación integrada y requiere un certificado de servidor de confianza.
3. Compila la solución y ejecuta todas las pruebas desde el Explorador de pruebas de Visual Studio o utiliza el siguiente comando después de compilar en Release.

```xml
<?xml version="1.0" encoding="utf-8"?>
<sqlServerTests connectionString="Server=localhost;Database=OpenLab4AllTests;Integrated Security=True;Encrypt=True;TrustServerCertificate=False" />
```

```sh
dotnet test source/OpenLab4All.Foundation.Data.SqlServer.sln -c Release --no-build
```

Si falta la configuración local y externa, se omiten las pruebas de integración. Para ejecutar solo esas pruebas, agrega `--filter "Category=SqlServerIntegration"`. La aplicación que utiliza el paquete NuGet proporciona su propia configuración de conexión.

### Qué cambia en la base de datos

La preparación comprueba el destino antes de ejecutar [Setup.sql](source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Setup.sql). Rechaza las bases del sistema, las que ya contienen objetos de usuario y las que ya tienen el esquema `ol4a_tests`. Crea ese esquema, dos tablas, filas de ejemplo y tres procedimientos. Al finalizar, incluso si falla una prueba, se comprueba la identidad de los objetos y se ejecuta [Cleanup.sql](source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Cleanup.sql) para eliminar solo los de esa ejecución. Se conservan la base de datos y su configuración de aislamiento.

Utiliza una base distinta para cada ejecución simultánea. Si fuerzas la detención, revisa los objetos que hayan quedado antes de volver a ejecutar las pruebas. La preparación rechaza el esquema de una ejecución anterior.

### Configuración externa

| Variable | Comportamiento |
|---|---|
| `OL4A_SQLSERVER_TEST_FILE` | Ruta de un XML con el atributo `connectionString` en la raíz o de un archivo de texto con la cadena de conexión. Tiene prioridad sobre el archivo local. |
| `OL4A_SQLSERVER_TEST_DATABASE` | Reemplaza el catálogo inicial solo cuando se selecciona el archivo externo. |
| `OL4A_SQLSERVER_TEST_TRUST_CERTIFICATE` | Valor booleano que reemplaza la opción durante las pruebas. Mantén habilitada la validación del certificado de forma predeterminada. |

### Solución de problemas

- **Pruebas omitidas**. Comprueba el nombre y la ubicación del archivo. Vuelve a compilar y actualiza el Explorador de pruebas después de agregar el archivo local.
- **Error de preparación**. Revisa la prioridad del archivo externo, los caracteres especiales en XML, el servidor, el catálogo inicial y los permisos. Las pruebas rechazan `master`. Debes crear la base previamente.
- **Certificado sin confianza**. Usa un certificado de confianza para el cliente con un nombre que coincida con el servidor. En una prueba aislada, usar temporalmente `TrustServerCertificate=True` con cifrado obligatorio omite la comprobación de la identidad del servidor. Consulta la [guía de certificados de Microsoft](https://learn.microsoft.com/es-es/sql/connect/ado-net/encryption-and-certificate-validation).
- **Error de limpieza**. Revisa el esquema reservado y la identidad de los objetos. Nunca vacíes una base ajena para conseguir que pase una prueba.

[Licencia Apache 2.0](LICENSE)
