namespace KZip;

internal sealed class SourceSizes : IDisposable
{
    private readonly Dictionary<string, long?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _active;
    private bool _disposed;

    public bool TryGet(string path, out long? bytes) => _cache.TryGetValue(path,out bytes);

    public async Task MeasureAsync(string[] paths, Action refresh)
    {
        if (_disposed) return;
        _active?.Cancel();
        using var source = new CancellationTokenSource();
        _active = source;
        var token = source.Token;
        try
        {
            var selected = new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
            foreach (var key in _cache.Keys.Where(k => !selected.Contains(k)).ToArray()) _cache.Remove(key);
            var pending = paths.Where(p => !_cache.ContainsKey(p)).ToArray();

            foreach (var group in pending.Chunk(128))
            {
                var result = await Task.Run(() => group.Select(path => Read(path, token)).ToArray(),token);
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < group.Length; i++) _cache[group[i]] = result[i];
                refresh();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (_active == source) _active = null; }
    }

    private static long? Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (!Directory.Exists(path)) return new FileInfo(path).Length;
            long total = 0;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*",options))
            {
                token.ThrowIfCancellationRequested();
                total = checked(total + file.Length);
            }
            return total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _active?.Cancel();
    }
}
