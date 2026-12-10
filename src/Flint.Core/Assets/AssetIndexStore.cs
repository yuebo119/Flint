// Flint 静态站点生成器
// 资产索引（2026-12-09，B2.1）：记录「源相对路径 → 源 mtime/size/哈希 + 产物相对路径/
// 哈希/mtime/size」，让重复构建跳过读文件、解码重编码与写盘三件事。
//
// 与 ContentCacheStore 分开的文件与魔数（FLASSET1）：内容 blob 是原始字节缓存，
// 资产索引是元数据，生命周期与失效条件不同（源 mtime/size 任一变化即失效）。
// 站点标识（siteHash）写进头部：跨站点共用缓存目录时整表失效回退全量。

using System.Buffers.Binary;
using System.Text;

namespace Flint.Core.Assets;

/// <summary>
/// 资产索引（单 blob，全量重写；条目 = 源相对路径 + 源 mtime/size + 产物信息）
/// </summary>
public sealed class AssetIndexStore
{
    /// <summary>blob 魔数（版本随格式演进；不匹配即视为无索引）</summary>
    private const string MagicText = "FLASSET1\n";

    private readonly Dictionary<string, AssetIndexEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ulong _siteHash;

    /// <summary>加载的条目数（诊断/测试用）</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// 创建空索引
    /// </summary>
    /// <param name="siteHash">站点标识（源目录规范路径的 64 位哈希）</param>
    public AssetIndexStore(ulong siteHash)
    {
        _siteHash = siteHash;
    }

    /// <summary>
    /// 从 blob 加载索引；文件不存在/魔数不符/站点标识不符/损坏时返回空索引
    /// （缓存永远不阻断构建）
    /// </summary>
    public static AssetIndexStore Load(string blobPath, ulong siteHash)
    {
        var store = new AssetIndexStore(siteHash);
        if (!File.Exists(blobPath))
        {
            return store;
        }

        try
        {
            var buffer = File.ReadAllBytes(blobPath);
            store.Parse(buffer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                       or EndOfStreamException or ArgumentException)
        {
            store._entries.Clear();
        }

        return store;
    }

    private void Parse(byte[] buffer)
    {
        var magic = Encoding.ASCII.GetBytes(MagicText);
        if (buffer.Length < magic.Length + 8 + 4)
        {
            return;
        }

        var span = buffer.AsSpan();
        if (!span[..magic.Length].SequenceEqual(magic))
        {
            return;
        }

        var pos = magic.Length;
        if (BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(pos, 8)) != _siteHash)
        {
            return; // 跨站点误用：整表失效（B3.2 同口径）
        }
        pos += 8;

        var count = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos, 4));
        pos += 4;
        for (var i = 0; i < count; i++)
        {
            var sourceRel = ReadString(span, ref pos);
            var sourceMtime = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(pos, 8));
            pos += 8;
            var sourceSize = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(pos, 8));
            pos += 8;
            var sourceHash = ReadString(span, ref pos);
            var outputRelative = ReadString(span, ref pos);
            var outputHash = ReadString(span, ref pos);
            var outputMtime = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(pos, 8));
            pos += 8;
            var outputSize = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos, 4));
            pos += 4;

            _entries[sourceRel] = new AssetIndexEntry(
                sourceMtime, sourceSize, sourceHash,
                outputRelative,
                outputHash.Length == 0 ? null : outputHash,
                outputMtime, outputSize);
        }
    }

    private static string ReadString(ReadOnlySpan<byte> span, ref int pos)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos, 4));
        pos += 4;
        if (length < 0 || pos + length > span.Length)
        {
            throw new ArgumentException($"资产索引记录段越界（pos={pos}, len={length}）");
        }
        var value = Encoding.UTF8.GetString(span.Slice(pos, length));
        pos += length;
        return value;
    }

    /// <summary>按源相对路径查条目</summary>
    public bool TryGet(string sourceRelativePath, out AssetIndexEntry entry) =>
        _entries.TryGetValue(sourceRelativePath, out entry!);

    /// <summary>写入/覆盖条目</summary>
    public void Set(string sourceRelativePath, AssetIndexEntry entry) => _entries[sourceRelativePath] = entry;

    /// <summary>
    /// 全量重写 blob（原子：临时文件 + 替换）。索引体积为每资产 ~150 字节，
    /// 千级资产几百 KB，全量重写成本可忽略
    /// </summary>
    public void Save(string blobPath)
    {
        var dir = Path.GetDirectoryName(blobPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var magic = Encoding.ASCII.GetBytes(MagicText);
        var records = new List<(string Key, byte[] SourceHash, byte[] OutputRel, byte[] OutputHash, AssetIndexEntry Entry)>();
        var total = magic.Length + 8 + 4;
        foreach (var (key, entry) in _entries)
        {
            var keyBytes = Encoding.UTF8.GetBytes(key);
            var sourceHashBytes = Encoding.UTF8.GetBytes(entry.SourceHash);
            var outputRelBytes = Encoding.UTF8.GetBytes(entry.OutputRelative);
            var outputHashBytes = Encoding.UTF8.GetBytes(entry.OutputHash ?? "");
            records.Add((key, sourceHashBytes, outputRelBytes, outputHashBytes, entry));
            total += 4 + keyBytes.Length + 8 + 8 + 4 + sourceHashBytes.Length
                     + 4 + outputRelBytes.Length + 4 + outputHashBytes.Length + 8 + 4;
        }

        var buffer = new byte[total];
        var span = buffer.AsSpan();
        magic.CopyTo(span);
        var pos = magic.Length;
        BinaryPrimitives.WriteUInt64LittleEndian(span.Slice(pos, 8), _siteHash);
        pos += 8;
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), records.Count);
        pos += 4;

        foreach (var (key, sourceHash, outputRel, outputHash, entry) in records)
        {
            var keyBytes = Encoding.UTF8.GetBytes(key);
            WriteBytes(span, ref pos, keyBytes);
            BinaryPrimitives.WriteInt64LittleEndian(span.Slice(pos, 8), entry.SourceMtimeTicks);
            pos += 8;
            BinaryPrimitives.WriteInt64LittleEndian(span.Slice(pos, 8), entry.SourceSize);
            pos += 8;
            WriteBytes(span, ref pos, sourceHash);
            WriteBytes(span, ref pos, outputRel);
            WriteBytes(span, ref pos, outputHash);
            BinaryPrimitives.WriteInt64LittleEndian(span.Slice(pos, 8), entry.OutputMtimeTicks);
            pos += 8;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), entry.OutputSize);
            pos += 4;
        }

        var tempPath = $"{blobPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tempPath, buffer);
            File.Move(tempPath, blobPath, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void WriteBytes(Span<byte> span, ref int pos, byte[] bytes)
    {
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), bytes.Length);
        pos += 4;
        bytes.CopyTo(span.Slice(pos));
        pos += bytes.Length;
    }
}

/// <summary>单条资产索引条目（路径均为相对路径，跨机器/checkout 可移植）</summary>
public sealed record AssetIndexEntry(
    long SourceMtimeTicks,
    long SourceSize,
    string SourceHash,
    string OutputRelative,
    string? OutputHash,
    long OutputMtimeTicks,
    int OutputSize);
