using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace TelaTradutor.Core.Translation;

/// <summary>
/// Traducoes guardadas entre sessoes (opcional, desligado por padrao). O arquivo e
/// protegido por DPAPI: so este usuario do Windows consegue abrir.
/// </summary>
public sealed class TranslationMemory
{
    private sealed record Entry(string K, string T, string? L);

    private readonly string _path;
    public string FilePath => _path;

    public TranslationMemory(string? path = null) => _path = path ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelaTradutor", "traducoes.dat");

    /// <summary>Preenche o cache; arquivo ausente ou ilegivel conta como vazio.</summary>
    public int Load(LruCache<string, TranslationResult> cache)
    {
        try
        {
            if (!File.Exists(_path)) return 0;
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(_path), null, DataProtectionScope.CurrentUser);
            using var zip = new GZipStream(new MemoryStream(plain), CompressionMode.Decompress);
            var entries = JsonSerializer.Deserialize<List<Entry>>(zip) ?? new();
            foreach (var e in entries)
            {
                var key = CacheKey.Upgrade(e.K, out bool fromBackup);
                // Traducao antiga da reserva: volta a valer com a reserva em uso, nunca no lugar de uma do servico principal.
                if (fromBackup && cache.TryGet(key, out _)) continue;
                cache.Add(key, new TranslationResult(e.T, e.L) { FromBackup = fromBackup });
            }
            return entries.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or InvalidDataException)
        {
            return 0;
        }
    }

    public void Save(LruCache<string, TranslationResult> cache)
    {
        var entries = cache.Export().Where(e => e.Value.Text.Length > 0 && !e.Value.FromBackup && !e.Value.OtherEngine)
            .Select(e => new Entry(e.Key, e.Value.Text, e.Value.DetectedLanguage)).ToList();
        if (entries.Count == 0) return;
        using var memory = new MemoryStream();
        using (var zip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true)) JsonSerializer.Serialize(zip, entries);
        var bytes = ProtectedData.Protect(memory.ToArray(), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path + ".tmp", bytes);
        File.Move(_path + ".tmp", _path, overwrite: true);
    }

    public void Delete()
    {
        try { File.Delete(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
