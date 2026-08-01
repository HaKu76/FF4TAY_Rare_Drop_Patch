using RareDropPatcher;

internal static class Program
{
    private static readonly byte[] ExpectedPatchedBytes =
    [
        0x90, 0x90, 0x90, 0x90, 0x90, 0x90,
        0xE9, 0x68, 0x00, 0x00, 0x00
    ];

    private static int Main(string[] args)
    {
        if (args.Length != 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Usage: PatcherSmokeTests <path-to-original-FF4A.exe>");
            return 2;
        }

        var sourcePath = Path.GetFullPath(args[0]);
        var tempRoot = Path.Combine(
            Path.GetTempPath(),
            "FF4TAY_RareDropPatcher_Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            TestApplyAndRestore(sourcePath, tempRoot);
            TestUnknownPatchBytesAreRejected(sourcePath, tempRoot);
            TestChangedContextIsRejected(sourcePath, tempRoot);
            TestWrongLengthIsRejected(sourcePath, tempRoot);
            TestInvalidExistingBackupIsRejected(sourcePath, tempRoot);
            Console.WriteLine("All patcher smoke tests passed.");
            return 0;
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void TestApplyAndRestore(string sourcePath, string tempRoot)
    {
        var testPath = Path.Combine(tempRoot, "apply", GameExePatcher.GameExeName);
        Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
        File.Copy(sourcePath, testPath);
        var original = File.ReadAllBytes(testPath);

        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Original, "source state");

        var applyResult = GameExePatcher.Apply(testPath);
        Assert(applyResult.Changed, "first apply changes the file");
        Assert(applyResult.BackupCreated, "first apply creates a backup");
        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Patched, "patched state");

        var patched = File.ReadAllBytes(testPath);
        Assert(
            patched.AsSpan(GameExePatcher.PatchOffset, GameExePatcher.PatchLength)
                .SequenceEqual(ExpectedPatchedBytes),
            "patched byte signature");
        AssertOnlyPatchRangeChanged(original, patched);

        var backup = File.ReadAllBytes(GameExePatcher.GetBackupPath(testPath));
        Assert(backup.AsSpan().SequenceEqual(original), "backup is exact pre-patch executable");

        var secondApply = GameExePatcher.Apply(testPath);
        Assert(!secondApply.Changed, "repeated apply is idempotent");

        var restoreResult = GameExePatcher.Restore(testPath);
        Assert(restoreResult.Changed, "restore changes a patched file");
        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Original, "restored state");
        Assert(File.ReadAllBytes(testPath).AsSpan().SequenceEqual(original), "exact restoration");

        var secondRestore = GameExePatcher.Restore(testPath);
        Assert(!secondRestore.Changed, "repeated restore is idempotent");
    }

    private static void TestUnknownPatchBytesAreRejected(string sourcePath, string tempRoot)
    {
        var testPath = Path.Combine(tempRoot, "unknown", GameExePatcher.GameExeName);
        Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
        File.Copy(sourcePath, testPath);
        WriteByte(testPath, GameExePatcher.PatchOffset, 0xCC);

        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Unsupported, "unknown patch state");
        var before = File.ReadAllBytes(testPath);
        AssertThrows<InvalidOperationException>(() => GameExePatcher.Apply(testPath), "unknown apply rejection");
        AssertThrows<InvalidOperationException>(() => GameExePatcher.Restore(testPath), "unknown restore rejection");
        Assert(File.ReadAllBytes(testPath).AsSpan().SequenceEqual(before), "unknown file remains untouched");
    }

    private static void TestChangedContextIsRejected(string sourcePath, string tempRoot)
    {
        var testPath = Path.Combine(tempRoot, "context", GameExePatcher.GameExeName);
        Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
        File.Copy(sourcePath, testPath);
        WriteByte(testPath, GameExePatcher.PatchOffset - 1, 0xCC);

        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Unsupported, "context rejection");
        AssertThrows<InvalidOperationException>(() => GameExePatcher.Apply(testPath), "changed context apply rejection");
    }

    private static void TestWrongLengthIsRejected(string sourcePath, string tempRoot)
    {
        var testPath = Path.Combine(tempRoot, "length", GameExePatcher.GameExeName);
        Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
        File.Copy(sourcePath, testPath);
        using (var stream = new FileStream(testPath, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            stream.SetLength(GameExePatcher.ExpectedFileLength - 1);
        }

        Assert(GameExePatcher.Inspect(testPath).State == PatchState.Unsupported, "length rejection");
    }

    private static void TestInvalidExistingBackupIsRejected(string sourcePath, string tempRoot)
    {
        var testPath = Path.Combine(tempRoot, "backup", GameExePatcher.GameExeName);
        Directory.CreateDirectory(Path.GetDirectoryName(testPath)!);
        File.Copy(sourcePath, testPath);
        File.WriteAllText(GameExePatcher.GetBackupPath(testPath), "invalid backup");
        var before = File.ReadAllBytes(testPath);

        AssertThrows<InvalidOperationException>(
            () => GameExePatcher.Apply(testPath),
            "invalid existing backup rejection");
        Assert(File.ReadAllBytes(testPath).AsSpan().SequenceEqual(before), "backup rejection leaves game untouched");
    }

    private static void AssertOnlyPatchRangeChanged(byte[] original, byte[] patched)
    {
        Assert(original.Length == patched.Length, "file length is preserved");
        for (var i = 0; i < original.Length; i++)
        {
            if (i < GameExePatcher.PatchOffset || i >= GameExePatcher.PatchOffset + GameExePatcher.PatchLength)
            {
                Assert(original[i] == patched[i], $"unexpected change at 0x{i:X}");
            }
        }
    }

    private static void WriteByte(string path, int offset, byte value)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        stream.Position = offset;
        stream.WriteByte(value);
        stream.Flush(flushToDisk: true);
    }

    private static void AssertThrows<TException>(Action action, string name)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Assertion failed: {name}");
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Assertion failed: {name}");
        }
    }
}
