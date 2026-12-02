using HenryHomestay.DAL;

namespace HenryHomestay.Tests;

public sealed class TestDatabaseFixture : IDisposable
{
    public string DbPath { get; }

    public TestDatabaseFixture()
    {
        DbPath = Path.Combine(Path.GetTempPath(), $"HenryHomestayTest_{Guid.NewGuid():N}.db");
        DatabaseConfigManager.UseIsolatedTestDatabase(DbPath);
        DbInitializer.Initialize();
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(DbPath)) File.Delete(DbPath);
            if (File.Exists(DbPath + "-wal")) File.Delete(DbPath + "-wal");
            if (File.Exists(DbPath + "-shm")) File.Delete(DbPath + "-shm");
        }
        catch
        {
            // Ignore cleanup lock
        }
    }
}

[CollectionDefinition("HomestayDb")]
public class HomestayDbCollection : ICollectionFixture<TestDatabaseFixture>
{
}
