// Flint 静态站点生成器
// 持久内容缓存（2026-10-22 引入，2026-12-10 改追加式）：
// 把内容文件的**原始字节**存成单个 blob，重复构建时用一次顺序读替代
// N 次按文件 open/read。
//
// 为什么缓存原始字节而非解析结果：
// - 实测（scripts/probes/scan-read-parallelism-probe.cs）读文件在 OS 层被
//   过滤驱动逐个 IRP 串行化，32 worker 仅 1.24~1.47x 加速——真正的成本是
//   「每文件一次 CreateFile+Read+Close」的 IRP 处理（60~103μs/文件），
//   而解析只有 5~8μs/文件且能真并行。缓存原始字节把 N 次 IRP 降为 1 次
//   顺序读，解析照常并行跑（且用当前构建的绝对路径，跨机器/checkout 可移植）
// - 解析结果缓存要多存 3 倍体积（HtmlContent+RawMarkdown+PlainText）且
//   反序列化成本接近解析成本，收益被吃掉
//
// 键 = （相对路径, mtime, size）：三者任一变化即重读重解析。size 来自
// 目录枚举缓冲区（FileSystemEntry.Length，零额外 syscall）；相对路径保证
// 缓存文件不含绝对路径（用户可能把 .flint-cache 提交进仓库）
//
// 格式 v2（B5.7/D40，追加式）：Magic + 记录流（每条 = len + payload），
// 无条目计数。加载时顺序扫描，同路径后写覆盖先写。未变化构建零写盘；
// 单文件改动只追加一条记录（原实现每次全量重写，万页 7.7MB）；文件大小
// 超过活跃内容两倍时整体重写压缩。
//
// 已知边界（与项目既有 mtime 粒度教训一致）：同一 mtime tick 内、同长度
// 的内容改写会漏检（NTFS 时间片下编辑器原子替换可能命中）

using System.Buffers.Binary;
using System.Text;

namespace Flint.Core.Content;

/// <summary>
/// 持久内容缓存（单 blob，追加式记录流；条目 = 相对路径 + mtime + 原始字节）
/// </summary>
public sealed class ContentCacheStore
{
    /// <summary>blob 魔数（版本号随格式演进，不匹配即视为无缓存）。
    /// v2 起为记录流格式；旧 v1 带条目计数，加载时记录错位即停止解析</summary>
    private const string DefaultMagicText = "FLCON2\n";

    /// <summary>本实例使用的魔数：内容 blob 与输出索引 blob 用不同魔数，
    /// 保证两种缓存文件互不误读（B3.2 格式版本隔离）</summary>
    private readonly byte[] _magic;

    private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>blob 读取的整块缓冲区（条目内容以 (Offset, Length) 切片引用，零逐条分配）</summary>
    private byte[] _buffer = [];

    /// <summary>追加写入的新条目内容（不在 _buffer 里；压缩时与缓冲切片一起重写）</summary>
    private readonly Dictionary<string, byte[]> _appended = new(StringComparer.Ordinal);

    /// <summary>条目内容字节总数（活跃大小；压缩阈值判定用）</summary>
    private long _liveBytes;

    private sealed record CacheEntry(long MtimeTicks, int Size, int Offset, int Length);

    /// <summary>
    /// 创建空缓存（无参 = 内容 blob 魔数；输出索引传入独立魔数）
    /// </summary>
    public ContentCacheStore(string? magic = null)
    {
        _magic = Encoding.ASCII.GetBytes(magic ?? DefaultMagicText);
    }

    /// <summary>加载的条目数（诊断/测试用）</summary>
    public int Count => _entries.Count;

    /// <summary>本次构建是否命中过缓存（诊断用）</summary>
    public int HitCount { get; private set; }

    /// <summary>本次构建需要重读的条目数（诊断用）</summary>
    public int MissCount { get; private set; }

    /// <summary>
    /// 从 blob 文件加载缓存；文件不存在/格式不符/损坏时静默返回空缓存
    /// （缓存永远不阻断构建——首次构建、清理后、格式升级均落到这条路径）
    /// </summary>
    public static ContentCacheStore Load(string blobPath, string? magic = null)
    {
        var store = new ContentCacheStore(magic);
        if (!File.Exists(blobPath))
        {
            return store;
        }

        try
        {
            var buffer = File.ReadAllBytes(blobPath);
            store.Parse(buffer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException or ArgumentException)
        {
            // 损坏的缓存按无缓存处理（重建即自愈）
            store._entries.Clear();
            store._liveBytes = 0;
        }

        return store;
    }

    private void Parse(byte[] buffer)
    {
        if (buffer.Length < _magic.Length + 4)
        {
            return;
        }

        var span = buffer.AsSpan();
        if (!span[.._magic.Length].SequenceEqual(_magic))
        {
            return;
        }

        // v2：记录流。每条 = len(i32) + payload；EOF 结束。截断/越界的尾部
        // 记录直接丢弃（原位追加的写入中断不会毁掉整个缓存）
        var pos = _magic.Length;
        while (pos + 4 <= span.Length)
        {
            var len = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(pos, 4));
            pos += 4;
            if (len < 0 || pos + len > span.Length)
            {
                break;
            }

            var record = span.Slice(pos, len);
            var contentOffset = pos + record.Length - 1; // 占位，实际在解析后重算
            pos += len;
            if (!TryParseRecord(record, out var path, out var mtimeTicks, out var size, out var offsetInRecord, out var contentLength))
            {
                continue; // 单条记录损坏：跳过它，后续记录仍可读
            }

            // 后写覆盖先写（追加式日志语义）
            if (_entries.Remove(path, out var old))
            {
                _liveBytes -= old.Length;
            }
            contentOffset = (pos - len) + offsetInRecord;
            _entries[path] = new CacheEntry(mtimeTicks, size, contentOffset, contentLength);
            _liveBytes += contentLength;
        }

        _buffer = buffer;
    }

    /// <summary>解析单条记录；offsetInRecord 是 payload 内内容相对整条记录的偏移</summary>
    private static bool TryParseRecord(
        ReadOnlySpan<byte> record, out string path, out long mtimeTicks, out int size,
        out int offsetInRecord, out int contentLength)
    {
        path = "";
        mtimeTicks = 0;
        size = 0;
        offsetInRecord = 0;
        contentLength = 0;

        var pos = 0;
        if (record.Length < 4)
        {
            return false;
        }
        var pathLen = BinaryPrimitives.ReadInt32LittleEndian(record.Slice(pos, 4));
        pos += 4;
        if (pathLen <= 0 || pos + pathLen > record.Length)
        {
            return false;
        }
        path = Encoding.UTF8.GetString(record.Slice(pos, pathLen));
        pos += pathLen;

        if (pos + 8 + 4 + 4 > record.Length)
        {
            return false;
        }
        mtimeTicks = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(pos, 8));
        pos += 8;
        size = BinaryPrimitives.ReadInt32LittleEndian(record.Slice(pos, 4));
        pos += 4;
        var len = BinaryPrimitives.ReadInt32LittleEndian(record.Slice(pos, 4));
        pos += 4;
        if (len < 0 || pos + len > record.Length)
        {
            return false;
        }

        offsetInRecord = pos;
        contentLength = len;
        return true;
    }

    private static ReadOnlySpan<byte> ReadSpan(ReadOnlySpan<byte> span, ref int pos, int length)
    {
        if (length < 0 || pos < 0 || pos + length > span.Length)
        {
            throw new ArgumentException($"缓存 blob 记录段越界（pos={pos}, len={length}, 总长={span.Length}）");
        }

        var slice = span.Slice(pos, length);
        pos += length;
        return slice;
    }

    private static int ReadInt(ReadOnlySpan<byte> span, ref int pos) =>
        BinaryPrimitives.ReadInt32LittleEndian(ReadSpan(span, ref pos, 4));

    /// <summary>
    /// 命中查询：键 = （相对路径, mtime, size）三者全等才命中；
    /// 内容以 <see cref="ReadOnlyMemory{T}"/> 切片返回（引用加载缓冲区或追加缓冲，零拷贝）
    /// </summary>
    public bool TryGet(string relativePath, long mtimeTicks, int size, out ReadOnlyMemory<byte> content)
    {
        if (_entries.TryGetValue(relativePath, out var entry) &&
            entry.MtimeTicks == mtimeTicks &&
            entry.Size == size &&
            TryResolveContent(relativePath, entry, out content))
        {
            HitCount++;
            return true;
        }

        MissCount++;
        content = default;
        return false;
    }

    /// <summary>
    /// 仅按路径命中（输出写盘跳过用）：输出产物的键是路径 + 内容哈希
    /// （哈希即 payload），无 mtime/size 语义——写入时两字段填 0
    /// </summary>
    public bool TryGetByPath(string relativePath, out ReadOnlyMemory<byte> content)
    {
        if (_entries.TryGetValue(relativePath, out var entry) &&
            TryResolveContent(relativePath, entry, out content))
        {
            HitCount++;
            return true;
        }

        MissCount++;
        content = default;
        return false;
    }

    /// <summary>
    /// 按路径取存档条目（含内容与 mtime；B5.7 条目集缩小全量重写用）：
    /// 与 TryGetByPath 的区别是同时给出元数据，不参与命中统计
    /// </summary>
    public bool TryGetEntry(string relativePath, out (long MtimeTicks, ReadOnlyMemory<byte> Content) entry)
    {
        entry = default;
        if (!_entries.TryGetValue(relativePath, out var cached) ||
            !TryResolveContent(relativePath, cached, out var content))
        {
            return false;
        }
        entry = (cached.MtimeTicks, content);
        return true;
    }

    private bool TryResolveContent(string path, CacheEntry entry, out ReadOnlyMemory<byte> content)
    {
        // 追加条目优先（同路径后写覆盖先写，与 Parse 的覆盖语义一致）
        if (_appended.TryGetValue(path, out var owned))
        {
            content = owned;
            return true;
        }

        if (entry.Offset >= 0 && entry.Length >= 0 && entry.Offset + entry.Length <= _buffer.Length)
        {
            content = _buffer.AsMemory(entry.Offset, entry.Length);
            return true;
        }

        content = default;
        return false;
    }

    /// <summary>
    /// 条目级写入（B5.7/D40）：未命中条目追加到 blob 末尾；当现存文件大小
    /// 超过活跃内容两倍时整体重写压缩。首次构建（文件不存在/为空）直接全量写。
    /// 任何错误由调用方转 CACHE001 告警
    /// </summary>
    public void AppendOrCompact(
        string blobPath,
        IEnumerable<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)> entries)
    {
        var list = new List<(string RelPath, long MtimeTicks, byte[] PathBytes, ReadOnlyMemory<byte> Content)>();
        long addedBytes = 0;
        foreach (var (relPath, mtimeTicks, content) in entries)
        {
            var pathBytes = Encoding.UTF8.GetBytes(relPath);
            list.Add((relPath, mtimeTicks, pathBytes, content));
            addedBytes += content.Length;
        }
        if (list.Count == 0)
        {
            return;
        }

        var fileSize = File.Exists(blobPath) ? new FileInfo(blobPath).Length : 0;
        var liveBytes = _liveBytes + addedBytes;
        if (fileSize == 0 || fileSize > liveBytes * 2)
        {
            // 压缩/首建：合并既有条目与本次新条目全量重写
            var merged = new List<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)>(AllEntries());
            foreach (var (relPath, mtimeTicks, _, content) in list)
            {
                merged.Add((relPath, mtimeTicks, content));
            }
            Save(blobPath, merged);
            return;
        }

        Append(blobPath, list);
    }

    /// <summary>既有条目（缓冲切片或追加缓冲）转可重写形态，压缩时与新增条目合并</summary>
    private IEnumerable<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)> AllEntries()
    {
        foreach (var (path, entry) in _entries)
        {
            if (TryResolveContent(path, entry, out var content))
            {
                yield return (path, entry.MtimeTicks, content);
            }
        }
    }

    /// <summary>追加记录到 blob 末尾并更新内存索引（新内容由本实例持有）</summary>
    private void Append(
        string blobPath,
        List<(string RelPath, long MtimeTicks, byte[] PathBytes, ReadOnlyMemory<byte> Content)> list)
    {
        var dir = Path.GetDirectoryName(blobPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        long total = 0;
        foreach (var (_, _, pathBytes, content) in list)
        {
            total += 4 + (4 + pathBytes.Length + 8 + 4 + 4 + content.Length);
        }

        var buffer = new byte[total];
        var span = buffer.AsSpan();
        var pos = 0;
        foreach (var (_, mtimeTicks, pathBytes, content) in list)
        {
            var recordLen = 4 + pathBytes.Length + 8 + 4 + 4 + content.Length;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), recordLen);
            pos += 4;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), pathBytes.Length);
            pos += 4;
            pathBytes.CopyTo(span.Slice(pos));
            pos += pathBytes.Length;
            BinaryPrimitives.WriteInt64LittleEndian(span.Slice(pos, 8), mtimeTicks);
            pos += 8;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), content.Length);
            pos += 4;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), content.Length);
            pos += 4;
            content.Span.CopyTo(span.Slice(pos));
            pos += content.Length;
        }

        using (var fs = new FileStream(blobPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
        {
            if (fs.Length == 0)
            {
                fs.Write(_magic);
            }
            fs.Seek(0, SeekOrigin.End);
            fs.Write(buffer);
        }

        // 内存索引同步：新内容由本实例持有（后续压缩重写时一并写出）
        foreach (var (relPath, mtimeTicks, _, content) in list)
        {
            var bytes = content.ToArray();
            if (_entries.Remove(relPath, out var old))
            {
                _liveBytes -= old.Length;
            }
            _appended[relPath] = bytes;
            _entries[relPath] = new CacheEntry(mtimeTicks, bytes.Length, -1, bytes.Length);
            _liveBytes += bytes.Length;
        }
    }

    /// <summary>
    /// 全量重写 blob（原子：临时文件 + 替换）。压缩与输出索引写盘用；
    /// 条目内容可能来自加载缓冲或追加缓冲，重写后统一落到新文件
    /// </summary>
    public void Save(string blobPath, IEnumerable<(string RelPath, long MtimeTicks, ReadOnlyMemory<byte> Content)> entries)
    {
        var dir = Path.GetDirectoryName(blobPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // 先算总长再一次写入（单次顺序写，避免逐条小写）
        var list = new List<(string RelPath, long MtimeTicks, byte[] PathBytes, ReadOnlyMemory<byte> Content)>();
        var total = _magic.Length;
        foreach (var (relPath, mtimeTicks, content) in entries)
        {
            var pathBytes = Encoding.UTF8.GetBytes(relPath);
            list.Add((relPath, mtimeTicks, pathBytes, content));
            total += 4 + (4 + pathBytes.Length + 8 + 4 + 4 + content.Length);
        }

        var buffer = new byte[total];
        var span = buffer.AsSpan();
        _magic.CopyTo(span);
        var pos = _magic.Length;

        foreach (var (_, mtimeTicks, pathBytes, content) in list)
        {
            var recordLen = 4 + pathBytes.Length + 8 + 4 + 4 + content.Length;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), recordLen);
            pos += 4;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), pathBytes.Length);
            pos += 4;
            pathBytes.CopyTo(span.Slice(pos));
            pos += pathBytes.Length;
            BinaryPrimitives.WriteInt64LittleEndian(span.Slice(pos, 8), mtimeTicks);
            pos += 8;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), content.Length);
            pos += 4;
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(pos, 4), content.Length);
            pos += 4;
            content.Span.CopyTo(span.Slice(pos));
            pos += content.Length;
        }

        // 临时文件名带随机后缀：同一站点上并发跑两个 --cache 构建时
        // 各写各的临时文件（固定名会互相覆盖，让 Move 失败或写出半截）
        var tempPath = $"{blobPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tempPath, buffer);
            File.Move(tempPath, blobPath, overwrite: true);
        }
        catch
        {
            // 失败时清掉自己的临时文件（避免残留堆积），原异常照抛给调用方
            // 转成构建告警（CACHE001）
            try
            {
                File.Delete(tempPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
