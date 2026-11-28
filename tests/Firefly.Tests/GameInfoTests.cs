using Firefly.Services;

// Mirrors the game's own Constants class so the version reader can be tested against a real assembly.
public static class Constants
{
    public const string GAME_VERSION = "1.5.78.11833";
}

namespace Firefly.Tests
{
    public class GameInfoTests
    {
        [Fact]
        public void Reads_game_version_constant_from_an_assembly()
        {
            using var tmp = new TempDir();
            var managed = TestUtil.FakeGame(tmp.Path);
            // The vanilla backup is a real assembly here; the main dll is junk, like a broken install.
            File.Copy(typeof(Constants).Assembly.Location, Path.Combine(managed, "Assembly-CSharp.dll.v"));

            Assert.Equal("1.5.78.11833", GameInfo.ReadGameVersion(managed));
        }

        [Fact]
        public void Returns_null_for_unreadable_assemblies()
        {
            using var tmp = new TempDir();
            Assert.Null(GameInfo.ReadGameVersion(TestUtil.FakeGame(tmp.Path)));
        }

        [Fact]
        public void Extracts_target_game_version_from_api_url()
        {
            Assert.Equal("1.5.78.11833", GameInfo.ApiGameVersion(
                "https://github.com/hk-modding/api/releases/download/1.5.78.11833-77/moddingapi.v77.windows.zip"));
            Assert.Null(GameInfo.ApiGameVersion("https://example.com/api.zip"));
        }

        [Fact]
        public void Backs_up_and_restores_saves()
        {
            using var tmp = new TempDir();
            var saves = Path.Combine(tmp.Path, "saves");
            Directory.CreateDirectory(saves);
            File.WriteAllText(Path.Combine(saves, "user1.dat"), "original");

            var svc = new SaveBackupService(saves, Path.Combine(tmp.Path, "backups"));
            var backup = svc.Create();
            Assert.Equal(1, backup.Files);

            File.WriteAllText(Path.Combine(saves, "user1.dat"), "broken");
            File.WriteAllText(Path.Combine(saves, "user2.dat"), "new");
            svc.Restore(svc.List().Last());

            Assert.Equal("original", File.ReadAllText(Path.Combine(saves, "user1.dat")));
            Assert.False(File.Exists(Path.Combine(saves, "user2.dat")));
            Assert.Equal(2, svc.List().Count); // the state before restoring was backed up too
        }
    }
}
