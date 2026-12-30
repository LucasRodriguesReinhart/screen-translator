using System.Text.Json;

namespace TelaTradutor.Core.Reading;

/// <summary>Um livro aberto antes e o ponto em que a leitura parou.</summary>
public sealed record ShelfItem(string Path, string Title, int Place, int Count)
{
    /// <summary>A lingua do livro, quando a pessoa corrigiu a descoberta.</summary>
    public string? Language { get; init; }
    /// <summary>Quanto ja foi lido, de 0 a 100.</summary>
    public int Percent => Count <= 1 ? 0 : (int)Math.Round(100.0 * Place / (Count - 1));
}

/// <summary>"Continuar lendo": os ultimos livros e onde cada um parou. So o caminho do arquivo e o titulo; textos colados e fotos nao entram.</summary>
public sealed class Shelf
{
    public const int Limit = 8;
    private readonly string _path;
    private List<ShelfItem> _items;

    public IReadOnlyList<ShelfItem> Items => _items;

    public Shelf(string path)
    {
        _path = path;
        _items = Load();
    }

    private List<ShelfItem> Load()
    {
        try
        {
            return UserFile.Read(_path) is { } bytes && JsonSerializer.Deserialize<List<ShelfItem?>>(bytes) is { } saved
                ? saved.OfType<ShelfItem>().Where(i => !string.IsNullOrWhiteSpace(i.Path) && !string.IsNullOrWhiteSpace(i.Title)).Take(Limit).ToList() : [];
        }
        // Uma lista estragada nao impede de ler: ela recomeca vazia.
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    public ShelfItem? Find(string path) => _items.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Poe o livro no comeco da lista, com o ponto em que esta.</summary>
    public void Keep(ShelfItem item)
    {
        if (_items.Count > 0 && _items[0] == item) return;
        _items = _items.Where(i => !i.Path.Equals(item.Path, StringComparison.OrdinalIgnoreCase)).Prepend(item).Take(Limit).ToList();
        Save();
    }

    public void Remove(string path)
    {
        _items = _items.Where(i => !i.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToList();
        Save();
    }

    private void Save()
    {
        try
        {
            if (_items.Count == 0) { UserFile.Delete(_path); return; }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(_path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(_items));
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        // Sem disco a lista vale ate fechar o programa.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
