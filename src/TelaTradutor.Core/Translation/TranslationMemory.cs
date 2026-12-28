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

    public const string FileName = "traducoes.dat";

    private readonly string _path;
    public string FilePath => _path;

    /// <summary>O arquivo existe e outro programa o segurava (antivirus, copia de seguranca): nada dele foi lido ainda.</summary>
    private bool _unread;

    public TranslationMemory(string? path = null) => _path = path ?? Path.Combine(UserFolders.Local, FileName);

    /// <summary>
    /// Preenche o cache; arquivo ausente ou estragado conta como vazio. Preso por outro programa nao: o que ha nele
    /// entra no proximo <see cref="Save"/>, que nunca grava por cima do que nao foi lido.
    /// </summary>
    public int Load(LruCache<string, TranslationResult> cache)
    {
        _unread = false;
        try
        {
            if (UserFile.Read(_path) is not { } bytes) return 0;
            var plain = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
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
        catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException) { return 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _unread = true;
            return 0;
        }
    }

    /// <summary>O que esta no arquivo e nao esta no cache.</summary>
    private IEnumerable<Entry> Missed(LruCache<string, TranslationResult> cache)
    {
        var old = new LruCache<string, TranslationResult>(int.MaxValue);
        Load(old);
        if (_unread) throw new IOException("As traduções guardadas estão em uso por outro programa; nada foi gravado por cima delas.");
        return Entries(old).Where(e => !cache.TryGet(e.K, out _)).ToList();
    }

    private static IEnumerable<Entry> Entries(LruCache<string, TranslationResult> cache) =>
        cache.Export().Where(e => e.Value.Text.Length > 0 && !e.Value.FromBackup && !e.Value.OtherEngine)
            .Select(e => new Entry(e.Key, e.Value.Text, e.Value.DetectedLanguage));

    public void Save(LruCache<string, TranslationResult> cache)
    {
        var entries = (_unread ? Missed(cache) : []).Concat(Entries(cache)).ToList();
        if (entries.Count == 0) return;
        using var memory = new MemoryStream();
        using (var zip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true)) JsonSerializer.Serialize(zip, entries);
        var bytes = ProtectedData.Protect(memory.ToArray(), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path + ".tmp", bytes);
        File.Move(_path + ".tmp", _path, overwrite: true);
    }

    /// <summary>Apaga o arquivo e o que uma gravacao interrompida tenha deixado. False = ainda ha algo no disco (outro programa o segura).</summary>
    public bool Delete()
    {
        _unread = false;
        // As duas, mesmo que a primeira falhe.
        return UserFile.Delete(_path) & UserFile.Delete(_path + ".tmp");
    }
}
