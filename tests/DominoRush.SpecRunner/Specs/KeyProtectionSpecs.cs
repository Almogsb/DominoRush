using DominoRush.Infrastructure;

namespace DominoRush.SpecRunner;

/// <summary>The local random key is encrypted at rest, survives reload, migrates a legacy plain key and refuses tampering.</summary>
internal static class KeyProtectionSpecs
{
    [Spec("KEY-01", "The local random key is stored in a DPAPI envelope, reloads to the same bytes, migrates a legacy plain key once and refuses a tampered envelope")]
    public static void EnvelopeAndLegacyMigration()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var writer = new AtomicFileWriter();
            IKeyProtector protector;
            if (OperatingSystem.IsWindows())
            {
                protector = new DpapiKeyProtector();
            }
            else
            {
                protector = new NoKeyProtector();
            }

            string path = Path.Combine(root, "secrets", "rng.key");
            byte[] created = ServerKeyStore.LoadOrCreate(path, writer, protector);
            byte[] stored = File.ReadAllBytes(path);
            Check.Equal(32, created.Length, "a 32-byte key is created");
            Check.True(stored.Length > 40 && stored[0] == (byte)'D' && stored[1] == (byte)'R' && stored[5] == (byte)'2', "the file is a DRKEY2 envelope");
            Check.True(ServerKeyStore.LoadOrCreate(path, writer, protector).SequenceEqual(created), "the same key reloads");

            byte[] legacy = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
            File.WriteAllBytes(path, legacy);
            Check.True(ServerKeyStore.LoadOrCreate(path, writer, protector).SequenceEqual(legacy), "a legacy plain key keeps working");
            Check.True(File.ReadAllBytes(path)[0] == (byte)'D', "the legacy key is encrypted in place");

            byte[] envelope = File.ReadAllBytes(path);
            envelope[^1] ^= 0xFF;
            File.WriteAllBytes(path, envelope);
            Check.Throws<InvalidDataException>(() => ServerKeyStore.LoadOrCreate(path, writer, protector), "a tampered envelope stops the start");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }
}
