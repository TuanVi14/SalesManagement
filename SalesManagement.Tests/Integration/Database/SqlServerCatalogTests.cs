using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using SalesManagement.Infrastructure.Persistence;

namespace SalesManagement.Tests.Integration.Database;

public sealed class SqlServerCatalogTests
{
    [SqlServerFact]
    public async Task ExistingDatabaseMatchesMappedObjectsAndColumns()
    {
        var connectionOptions = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionVariable))
        {
            TrustServerCertificate = false,
            PersistSecurityInfo = false
        };
        if (connectionOptions.Encrypt == SqlConnectionEncryptOption.Optional)
        {
            connectionOptions.Encrypt = SqlConnectionEncryptOption.Mandatory;
        }

        Assert.False(string.IsNullOrWhiteSpace(connectionOptions.InitialCatalog),
            "Specify the database explicitly in the catalog test connection string.");

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionOptions.ConnectionString)
            .Options;
        await using var context = new AppDbContext(options);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT DB_NAME();

            SELECT s.name, o.name, CONVERT(char(1), o.type), c.name, t.name,
                   c.max_length, c.precision, c.scale, c.is_nullable
            FROM sys.objects AS o
            JOIN sys.schemas AS s ON s.schema_id = o.schema_id
            JOIN sys.columns AS c ON c.object_id = o.object_id
            JOIN sys.types AS t ON t.user_type_id = c.user_type_id
            WHERE o.type IN ('U', 'V') AND o.is_ms_shipped = 0;
            """;

        var actualColumns = new Dictionary<(string Schema, string Object, string Kind, string Column),
            (string StoreType, bool IsNullable)>();
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(connectionOptions.InitialCatalog, reader.GetString(0), ignoreCase: true);
        Assert.True(await reader.NextResultAsync());
        while (await reader.ReadAsync())
        {
            var identifier = (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3));
            var storeType = FormatStoreType(reader.GetString(4), reader.GetInt16(5), reader.GetByte(6), reader.GetByte(7));
            actualColumns.Add(identifier, (storeType, reader.GetBoolean(8)));
        }

        var expectedTables = model.Tables.SelectMany(table => table.Columns.Select(column =>
            (Identifier: (table.Schema!, table.Name, "U", column.Name), column.StoreType, column.IsNullable)));
        var expectedViews = model.Views.SelectMany(view => view.Columns.Select(column =>
            (Identifier: (view.Schema!, view.Name, "V", column.Name), column.StoreType, column.IsNullable)));
        var expectedColumns = expectedTables.Concat(expectedViews).ToDictionary(column => column.Identifier);
        var expectedObjects = model.Tables.Select(table => (table.Schema!, table.Name, "U"))
            .Concat(model.Views.Select(view => (view.Schema!, view.Name, "V")))
            .ToHashSet();
        var missing = expectedColumns.Keys.Except(actualColumns.Keys).Order().ToList();
        var unexpected = actualColumns.Keys
            .Where(column => expectedObjects.Contains((column.Schema, column.Object, column.Kind)))
            .Except(expectedColumns.Keys)
            .Order()
            .ToList();
        var differences = new List<string>();
        differences.AddRange(missing.Select(column => $"Missing column {column}"));
        differences.AddRange(unexpected.Select(column => $"Unexpected column {column}"));

        // SQL Server may infer nullable metadata for view expressions even when the result cannot be null.
        // Compare view column names here. Compare types and nullability for all mapped table columns.
        foreach (var column in expectedTables)
        {
            if (!actualColumns.TryGetValue(column.Identifier, out var actual))
            {
                continue;
            }

            if (!string.Equals(column.StoreType, actual.StoreType, StringComparison.OrdinalIgnoreCase)
                || column.IsNullable != actual.IsNullable)
            {
                differences.Add($"{column.Identifier}: EF {column.StoreType} (nullable={column.IsNullable}), " +
                    $"SQL {actual.StoreType} (nullable={actual.IsNullable})");
            }
        }

        Assert.True(differences.Count == 0, string.Join(Environment.NewLine, differences));
    }

    private static string FormatStoreType(string name, short byteLength, byte precision, byte scale) => name switch
    {
        "nvarchar" or "nchar" => byteLength == -1 ? $"{name}(max)" : $"{name}({byteLength / 2})",
        "varchar" or "char" or "varbinary" or "binary" => byteLength == -1 ? $"{name}(max)" : $"{name}({byteLength})",
        "decimal" or "numeric" => $"{name}({precision},{scale})",
        "datetime2" or "datetimeoffset" or "time" => $"{name}({scale})",
        "timestamp" => "rowversion",
        _ => name
    };
}

internal sealed class SqlServerFactAttribute : FactAttribute
{
    internal const string ConnectionVariable = "SALESMANAGEMENT_TEST_SQL_CONNECTION";

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to run this read-only SQL Server catalog check.";
        }
    }
}
