using System.Data;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests;

public class SqlParameterTests
{
  private readonly IDataAccess _access = new SqlDataAccess(new SqlServerConnectionString());

  [Fact]
  public void ParameterFactory_CreatesIndependentNativeParameters()
  {
    var first = Assert.IsType<SqlParameter>(_access.CreateParameter());
    var second = Assert.IsType<SqlParameter>(_access.CreateParameter());
    Assert.NotSame(first, second);
    first.ParameterName = "@first";
    Assert.Empty(second.ParameterName);
    using var command = new SqlCommand();
    command.Parameters.Add(first);
    command.Parameters.Add(second);
    Assert.Same(first, command.Parameters[0]);
    Assert.Same(second, command.Parameters[1]);
  }

  [Theory]
  [InlineData("@ProductId")]
  [InlineData("ProductId")]
  public void Input_PreservesNamesAndZero(string name)
  {
    var parameter = Assert.IsType<SqlParameter>(_access.CreateParameter(name, DbType.Int32, 0));
    Assert.Equal(name, parameter.ParameterName);
    Assert.Equal(0, parameter.Value);
    Assert.Equal(SqlDbType.Int, parameter.SqlDbType);
    Assert.Equal(ParameterDirection.Input, parameter.Direction);
  }

  [Fact]
  public void InputOutput_PreservesDecimalMetadata()
  {
    var parameter = Assert.IsType<SqlParameter>(_access.CreateParameter("@amount", DbType.Decimal,
      123.4500m, ParameterDirection.InputOutput, precision: 18, scale: 4));
    Assert.Equal(SqlDbType.Decimal, parameter.SqlDbType);
    Assert.Equal(18, parameter.Precision);
    Assert.Equal(4, parameter.Scale);
    Assert.Equal(123.4500m, parameter.Value);
    Assert.Equal(ParameterDirection.InputOutput, parameter.Direction);
  }

  [Fact]
  public void Procedure_PreservesOutputAndReturnParameterIdentity()
  {
    var input = _access.CreateParameter("@id", DbType.Int32, 42);
    var output = _access.CreateParameter("@message", DbType.String, direction: ParameterDirection.Output, size: 200);
    var status = _access.CreateParameter("@status", DbType.Int32, direction: ParameterDirection.ReturnValue);
    var procedure = DataCommand.Procedure("dbo.Example", new[] { input, output, status }, 45);
    Assert.Equal(CommandType.StoredProcedure, procedure.CommandType);
    Assert.Equal(45, procedure.CommandTimeoutSeconds);
    Assert.Same(input, procedure.Parameters[0]);
    Assert.Same(output, procedure.Parameters[1]);
    Assert.Same(status, procedure.Parameters[2]);
    Assert.Equal(DBNull.Value, output.Value);
    Assert.Equal(ParameterDirection.Output, output.Direction);
    Assert.Equal(200, output.Size);
    Assert.Equal(ParameterDirection.ReturnValue, status.Direction);
    Assert.Equal(SqlDbType.NVarChar, Assert.IsType<SqlParameter>(output).SqlDbType);
  }

  [Fact]
  public void NullAndEmptyString_AreDistinct()
  {
    var missing = _access.CreateParameter("@first", DbType.String, null);
    var empty = _access.CreateParameter("@second", DbType.String, string.Empty);
    Assert.Same(DBNull.Value, missing.Value);
    Assert.Equal(string.Empty, empty.Value);
  }
}
