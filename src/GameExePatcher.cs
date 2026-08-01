using System.Buffers.Binary;
using System.IO;

namespace RareDropPatcher;

public enum PatchState
{
    Missing,
    Original,
    Patched,
    Unsupported,
    Error
}

public sealed record PatchInspection(PatchState State, string Detail, string FilePath);

public sealed record PatchOperationResult(
    bool Changed,
    bool BackupCreated,
    PatchInspection Inspection);

public static class GameExePatcher
{
    public const string GameExeName = "FF4A.exe";
    public const int ExpectedFileLength = 2_550_784;
    public const int PatchOffset = 0x952CD;
    public const int PatchLength = 11;

    private const ushort ExpectedMachine = 0x014C;
    private const ushort ExpectedSectionCount = 5;
    private const ushort ExpectedOptionalHeaderMagic = 0x010B;
    private const uint ExpectedTimestamp = 0x553FA9C5;
    private const int ContextLength = 16;

    private static readonly byte[] OriginalBytes =
    [
        0x0F, 0x82, 0x0A, 0x01, 0x00, 0x00,
        0x68, 0x00, 0x01, 0x00, 0x00
    ];

    private static readonly byte[] PatchedBytes =
    [
        0x90, 0x90, 0x90, 0x90, 0x90, 0x90,
        0xE9, 0x68, 0x00, 0x00, 0x00
    ];

    private static readonly byte[] ContextBefore =
    [
        0xFA, 0x05, 0x8B, 0xCA, 0xC1, 0xE9, 0x1F, 0x03,
        0xCA, 0x03, 0xCF, 0x83, 0xC4, 0x04, 0x3B, 0xCE
    ];

    private static readonly byte[] ContextAfter =
    [
        0xE8, 0x03, 0x65, 0xFC, 0xFF, 0x8B, 0x4D, 0xE0,
        0x8B, 0xF0, 0x69, 0xC9, 0xFF, 0x00, 0x00, 0x00
    ];

    public static string ResolveGameExecutable(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        var initialDirectory = new DirectoryInfo(Path.GetFullPath(baseDirectory));
        DirectoryInfo? current = initialDirectory;

        for (var depth = 0; depth < 4 && current is not null; depth++)
        {
            var candidate = Path.Combine(current.FullName, GameExeName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return Path.Combine(initialDirectory.FullName, GameExeName);
    }

    public static string GetBackupPath(string exePath) => $"{exePath}.rare-drop.bak";

    public static PatchInspection Inspect(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);

        if (!File.Exists(exePath))
        {
            return new PatchInspection(
                PatchState.Missing,
                $"未找到 {GameExeName}。",
                exePath);
        }

        try
        {
            using var stream = new FileStream(
                exePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            return InspectOpenedStream(stream, exePath);
        }
        catch (Exception ex)
        {
            return new PatchInspection(
                PatchState.Error,
                $"无法读取游戏程序：{ex.Message}",
                exePath);
        }
    }

    public static PatchOperationResult Apply(string exePath) => ChangePatch(
        exePath,
        requiredState: PatchState.Original,
        targetState: PatchState.Patched,
        bytesToWrite: PatchedBytes,
        rollbackBytes: OriginalBytes,
        createBackup: true);

    public static PatchOperationResult Restore(string exePath) => ChangePatch(
        exePath,
        requiredState: PatchState.Patched,
        targetState: PatchState.Original,
        bytesToWrite: OriginalBytes,
        rollbackBytes: PatchedBytes,
        createBackup: false);

    private static PatchOperationResult ChangePatch(
        string exePath,
        PatchState requiredState,
        PatchState targetState,
        byte[] bytesToWrite,
        byte[] rollbackBytes,
        bool createBackup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);

        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException($"未找到 {GameExeName}。", exePath);
        }

        using var stream = new FileStream(
            exePath,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None);

        var current = InspectOpenedStream(stream, exePath);
        if (current.State == targetState)
        {
            return new PatchOperationResult(false, false, current);
        }

        if (current.State != requiredState)
        {
            throw new InvalidOperationException(current.Detail);
        }

        var backupCreated = false;
        if (createBackup)
        {
            backupCreated = CreateBackupIfMissing(stream, GetBackupPath(exePath));
        }

        WriteAt(stream, PatchOffset, bytesToWrite);
        stream.Flush(flushToDisk: true);

        var verified = InspectOpenedStream(stream, exePath);
        if (verified.State != targetState)
        {
            try
            {
                WriteAt(stream, PatchOffset, rollbackBytes);
                stream.Flush(flushToDisk: true);
            }
            catch
            {
                throw new IOException(
                    "写入后校验失败，且自动回滚失败。请从 .rare-drop.bak 备份恢复游戏程序。");
            }

            throw new IOException("写入后校验失败，修改已自动回滚。");
        }

        return new PatchOperationResult(true, backupCreated, verified);
    }

    private static bool CreateBackupIfMissing(FileStream source, string backupPath)
    {
        if (File.Exists(backupPath))
        {
            var existingBackup = Inspect(backupPath);
            if (existingBackup.State != PatchState.Original)
            {
                throw new InvalidOperationException(
                    $"现有安全备份未通过校验：{existingBackup.Detail} 请先将该备份移走或重命名。");
            }

            return false;
        }

        var backupFileCreated = false;
        try
        {
            source.Position = 0;
            using var backup = new FileStream(
                backupPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);
            backupFileCreated = true;

            source.CopyTo(backup);
            backup.Flush(flushToDisk: true);

            if (backup.Length != source.Length)
            {
                throw new IOException("安全备份写入不完整，已取消应用补丁。");
            }

            return true;
        }
        catch
        {
            if (backupFileCreated)
            {
                try
                {
                    File.Delete(backupPath);
                }
                catch
                {
                    // Preserve the original backup error; a partial file is never overwritten later.
                }
            }

            throw;
        }
    }

    private static PatchInspection InspectOpenedStream(Stream stream, string exePath)
    {
        var versionError = ValidateExecutableVersion(stream);
        if (versionError is not null)
        {
            return new PatchInspection(PatchState.Unsupported, versionError, exePath);
        }

        var patchBytes = ReadAt(stream, PatchOffset, PatchLength);
        if (patchBytes.AsSpan().SequenceEqual(OriginalBytes))
        {
            return new PatchInspection(
                PatchState.Original,
                "当前版本受支持，尚未应用稀有掉落补丁。",
                exePath);
        }

        if (patchBytes.AsSpan().SequenceEqual(PatchedBytes))
        {
            return new PatchInspection(
                PatchState.Patched,
                "稀有道具 100% 掉落补丁已应用。",
                exePath);
        }

        return new PatchInspection(
            PatchState.Unsupported,
            $"补丁区域包含未知字节：{Convert.ToHexString(patchBytes)}。为避免损坏文件，已禁止写入。",
            exePath);
    }

    private static string? ValidateExecutableVersion(Stream stream)
    {
        if (stream.Length != ExpectedFileLength)
        {
            return $"不支持此 FF4A.exe：文件大小为 {stream.Length:N0} 字节，预期为 {ExpectedFileLength:N0} 字节。";
        }

        var dosHeader = ReadAt(stream, 0, 0x40);
        if (dosHeader[0] != (byte)'M' || dosHeader[1] != (byte)'Z')
        {
            return "目标文件不是有效的 Windows 可执行文件（缺少 MZ 标记）。";
        }

        var peOffset = BinaryPrimitives.ReadInt32LittleEndian(dosHeader.AsSpan(0x3C, 4));
        if (peOffset < 0x40 || peOffset > stream.Length - 26)
        {
            return "目标文件的 PE 头偏移无效。";
        }

        var coffHeader = ReadAt(stream, peOffset, 26);
        if (coffHeader[0] != (byte)'P' || coffHeader[1] != (byte)'E' ||
            coffHeader[2] != 0 || coffHeader[3] != 0)
        {
            return "目标文件不是有效的 Windows 可执行文件（缺少 PE 标记）。";
        }

        var machine = BinaryPrimitives.ReadUInt16LittleEndian(coffHeader.AsSpan(4, 2));
        var sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(coffHeader.AsSpan(6, 2));
        var timestamp = BinaryPrimitives.ReadUInt32LittleEndian(coffHeader.AsSpan(8, 4));
        var optionalHeaderMagic = BinaryPrimitives.ReadUInt16LittleEndian(coffHeader.AsSpan(24, 2));

        if (machine != ExpectedMachine ||
            sectionCount != ExpectedSectionCount ||
            timestamp != ExpectedTimestamp ||
            optionalHeaderMagic != ExpectedOptionalHeaderMagic)
        {
            return "不支持此 FF4A.exe 版本：PE 版本信息与已验证的 Steam x86 版不匹配。";
        }

        var before = ReadAt(stream, PatchOffset - ContextLength, ContextLength);
        var after = ReadAt(stream, PatchOffset + PatchLength, ContextLength);
        if (!before.AsSpan().SequenceEqual(ContextBefore) ||
            !after.AsSpan().SequenceEqual(ContextAfter))
        {
            return "补丁点附近的代码与已验证版本不匹配。为避免损坏文件，已禁止写入。";
        }

        return null;
    }

    private static byte[] ReadAt(Stream stream, long offset, int count)
    {
        var buffer = new byte[count];
        stream.Position = offset;

        var totalRead = 0;
        while (totalRead < count)
        {
            var read = stream.Read(buffer, totalRead, count - totalRead);
            if (read == 0)
            {
                throw new EndOfStreamException("读取游戏程序时遇到意外的文件结尾。");
            }

            totalRead += read;
        }

        return buffer;
    }

    private static void WriteAt(Stream stream, long offset, byte[] bytes)
    {
        stream.Position = offset;
        stream.Write(bytes, 0, bytes.Length);
    }
}
