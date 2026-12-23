using System.Data;
using OpenLab4All.Foundation.Data.Conversion;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;
using OpenLab4All.Foundation.Data.Mapping;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  [SqlServerTheory]
  [InlineData(1, ScalarState.Value, 0)]
  [InlineData(2, ScalarState.DbNull, null)]
  [InlineData(3, ScalarState.Value, 7)]
  [InlineData(999, ScalarState.NoRow, null)]
  public async Task Scalars_DistinguishZeroNullMissingAndValue(int id, ScalarState state, int? expected)
  {
    var command = DataCommand.Procedure("ol4a_tests.ReadQuantity", new[] { Db.CreateParameter("@Id", DbType.Int32, id) });
    var optional = new[] { Db.ExecuteScalarOptional<int>(command), await Db.ExecuteScalarOptionalAsync<int>(command) };
    foreach (var result in optional)
    {
      var scalar = Success(result);
      Assert.Equal(state, scalar.State);
      Assert.Equal(expected.HasValue, scalar.HasValue);
      if (expected.HasValue)
        Assert.Equal(expected.Value, scalar.Value);
      else
        Assert.Throws<InvalidOperationException>(() => scalar.Value);
    }

    var required = new[] { Db.ExecuteScalar<long>(command), await Db.ExecuteScalarAsync<long>(command) };
    foreach (var result in required)
    {
      if (expected.HasValue)
        Assert.Equal((long)expected.Value, Success(result));
      else
        Failure<InvalidOperationException>(result);
    }
  }

  [SqlServerFact]
  public async Task Scalars_ConvertTheFirstCellAndRejectInvalidOrLossyValues()
  {
    Assert.Equal(123456789.9876m, Success(Db.ExecuteScalar<decimal>(
      DataCommand.Text("SELECT Amount, Id FROM ol4a_tests.Stock ORDER BY Id"))));
    Assert.Equal(Guid.Parse("4ec3d54b-796e-4532-909c-d19143c401c1"), Success(await Db.ExecuteScalarAsync<Guid>(
      DataCommand.Text("SELECT CONVERT(nvarchar(36), Batch) FROM ol4a_tests.Stock WHERE Id = 1"))));
    Assert.False(Success(Db.ExecuteScalar<bool>(DataCommand.Text("SELECT Active FROM ol4a_tests.Stock WHERE Id = 1"))));
    Assert.Equal(string.Empty, Success(await Db.ExecuteScalarAsync<string>(
      DataCommand.Text("SELECT Label FROM ol4a_tests.Stock WHERE Id = 2"))));
    Failure<FormatException>(Db.ExecuteScalar<int>(DataCommand.Text("SELECT N'invalid'")));
    Failure<OverflowException>(await Db.ExecuteScalarAsync<byte>(DataCommand.Text("SELECT 256")));
    Failure<InvalidCastException>(Db.ExecuteScalarOptional<int>(DataCommand.Text("SELECT 1.5")));
    Failure<InvalidCastException>(await Db.ExecuteScalarOptionalAsync<bool>(DataCommand.Text("SELECT 2")));
  }

  private sealed class StockItem
  {
    public StockItem(DataRow row)
    {
      Id = row.Field<int>("Id");
      Quantity = row.Field<int?>("Quantity");
    }

    public int Id { get; }
    public int? Quantity { get; }
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task DataSet_MapsByPositionNameAndRowConstructor(bool asyncCall)
  {
    var command = DataCommand.Text("""
      SELECT Id, Quantity FROM ol4a_tests.Stock ORDER BY Id;
      SELECT Id, Quantity FROM ol4a_tests.Stock WHERE 1 = 0;
      SELECT Id, Quantity FROM ol4a_tests.Stock WHERE Id = 3;
      """);
    static List<StockItem> Map(DataSet data)
    {
      Assert.Equal(1, DataSetMapper.MapFirst<StockItem>(data).Id);
      Assert.Equal(3, DataSetMapper.MapSingle(data, "Table2", row => row.Field<int>("Id")));
      Assert.Equal(7, DataSetMapper.MapOptional<StockItem>(data, 2)!.Quantity);
      Assert.Null(DataSetMapper.MapOptional<StockItem>(data, 1));
      Assert.Null(DataSetMapper.MapFirstOrDefault<StockItem>(data.Tables[1]));
      Assert.False(DataSetMapper.TryMapSingle<StockItem>(data, "Table1", out _));
      Assert.True(DataSetMapper.TryMapSingle<StockItem>(data, out var item, 2));
      Assert.Equal(3, item.Id);
      return DataSetMapper.MapList<StockItem>(data, "Table");
    }

    var items = Success(asyncCall ? await Db.ExecuteDataSetAsync(command, Map) : Db.ExecuteDataSet(command, Map));
    Assert.Equal(new[] { 1, 2, 3 }, items.Select(item => item.Id));
    Assert.Equal(new int?[] { 0, null, 7 }, items.Select(item => item.Quantity));
  }

  [SqlServerFact]
  public async Task DataSet_RejectsWrongCardinalityAndPreservesTransformErrors()
  {
    var many = DataCommand.Text("SELECT Id, Quantity FROM ol4a_tests.Stock");
    var empty = DataCommand.Text("SELECT Id, Quantity FROM ol4a_tests.Stock WHERE 1 = 0");
    Failure<InvalidOperationException>(Db.ExecuteDataSet(many, ds => DataSetMapper.MapSingle<StockItem>(ds)));
    Failure<InvalidOperationException>(await Db.ExecuteDataSetAsync(empty, ds => DataSetMapper.MapFirst<StockItem>(ds)));
    Failure<IndexOutOfRangeException>(Db.ExecuteDataSet(many, ds => DataSetMapper.MapList<StockItem>(ds, 1)));
    var error = new DataException("Synthetic mapping error.");
    var result = await Db.ExecuteDataSetAsync<int>(many, _ => throw error);
    Assert.Same(error, Failure<DataException>(result));
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task DataSet_HandlesBatchesWithoutRowsAndDuplicateOrUnnamedColumns(bool asyncCall)
  {
    var noRows = DataCommand.Text("UPDATE ol4a_tests.Writes SET Note = N'unused' WHERE 1 = 0");
    using var empty = Success(asyncCall ? await Db.ExecuteDataSetAsync(noRows) : Db.ExecuteDataSet(noRows));
    Assert.Empty(empty.Tables);
    var command = DataCommand.Text("UPDATE ol4a_tests.Writes SET Note = N'unused' WHERE 1 = 0; SELECT 1 AS Id, 2 AS Id, 3;");
    using var data = Success(asyncCall ? await Db.ExecuteDataSetAsync(command) : Db.ExecuteDataSet(command));
    var table = Assert.Single(data.Tables.Cast<DataTable>());
    Assert.Equal(new[] { "Id", "Id1", "Column3" }, table.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
    Assert.Equal(new object[] { 1, 2, 3 }, table.Rows[0].ItemArray);
  }
}
