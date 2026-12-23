CREATE SCHEMA ol4a_tests;
GO
CREATE TABLE ol4a_tests.Stock (
  Id int NOT NULL PRIMARY KEY,
  Label nvarchar(60) NOT NULL,
  Quantity int NULL,
  Amount decimal(19,4) NOT NULL,
  Active bit NOT NULL,
  RecordedAt datetime2(7) NOT NULL,
  Batch uniqueidentifier NOT NULL,
  Payload varbinary(32) NULL
);
INSERT ol4a_tests.Stock (Id, Label, Quantity, Amount, Active, RecordedAt, Batch, Payload)
VALUES
  (1, N'Café 雪', 0, 123456789.9876, 0, '2026-12-23T01:02:03.1234567', '4ec3d54b-796e-4532-909c-d19143c401c1', 0x0001FEFF),
  (2, N'', NULL, -5.7500, 1, '2026-01-01', NEWID(), NULL),
  (3, N'Item 3', 7, 9.1250, 1, '2026-06-10', NEWID(), 0x);
CREATE TABLE ol4a_tests.Writes (
  Id int NOT NULL PRIMARY KEY,
  Note nvarchar(100) NOT NULL,
  Amount decimal(19,4) NOT NULL DEFAULT (0)
);
GO
CREATE PROCEDURE ol4a_tests.ReadStock
  @MinimumId int,
  @Total int OUTPUT
AS
BEGIN
  SET NOCOUNT ON;
  SELECT * FROM ol4a_tests.Stock WHERE Id >= @MinimumId ORDER BY Id;
  SET @Total = @@ROWCOUNT;
  SELECT Id, Label FROM ol4a_tests.Stock WHERE 1 = 0;
  SELECT SUM(Amount) AS TotalAmount FROM ol4a_tests.Stock WHERE Id >= @MinimumId;
  SELECT @Total AS Items, N'last' AS Marker;
  RETURN 27;
END
GO
CREATE PROCEDURE ol4a_tests.RecordWrite
  @Id int,
  @Note nvarchar(100),
  @Amount decimal(19,4) OUTPUT,
  @Echo nvarchar(100) OUTPUT
AS
BEGIN
  SET NOCOUNT ON;
  SET @Amount = @Amount + 0.0101;
  SET @Echo = @Note;
  INSERT ol4a_tests.Writes (Id, Note, Amount) VALUES (@Id, @Note, @Amount);
  RETURN 31;
END
GO
CREATE PROCEDURE ol4a_tests.ReadQuantity @Id int
AS
BEGIN
  SET NOCOUNT ON;
  SELECT Quantity FROM ol4a_tests.Stock WHERE Id = @Id;
END
