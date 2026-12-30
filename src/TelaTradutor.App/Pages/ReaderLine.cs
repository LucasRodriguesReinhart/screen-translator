using System.ComponentModel;
using System.Windows;
using TelaTradutor.Core.Reading;

namespace TelaTradutor.App;

/// <summary>Um trecho na lista do Leitor. Ate a traducao chegar o original ocupa o lugar dela, apagado, para nada pular depois.</summary>
public sealed class ReaderLine(int index, int count, Piece piece, string source) : INotifyPropertyChanged
{
    private string? _translation;
    private string? _target;
    private bool _open, _speaking, _both;

    public int Index => index;
    public PieceKind Kind => piece.Kind;
    public string Original => piece.Text;

    /// <summary>O que a pessoa le: a traducao ou, enquanto ela nao vem, o original.</summary>
    public string Text => _translation ?? piece.Text;
    public bool Waiting => _translation == null && piece.Kind != PieceKind.Break;
    public string? Translation => _translation;

    /// <summary>O original embaixo, porque a pessoa pediu neste trecho ou em todos.</summary>
    public bool ShowsOriginal => (_open || _both) && _translation != null && _translation != piece.Text;
    public bool Speaking { get => _speaking; set => Set(ref _speaking, value); }
    public bool Open { get => _open; set => Set(ref _open, value); }
    public bool Both { get => _both; set => Set(ref _both, value); }

    /// <summary>A lingua do que esta a mostra, para a letra certa de cada escrita.</summary>
    public string Language => _translation == null ? source : _target!;
    public string OriginalLanguage => source;
    public FlowDirection Flow => Way(Language);
    public FlowDirection OriginalFlow => Way(source);
    private static FlowDirection Way(string language) => language.StartsWith("ar", StringComparison.Ordinal) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>O respiro antes e depois: titulos se afastam do que veio antes, e as pontas do livro, da borda.</summary>
    public Thickness Room => new(0, index == 0 ? 18 : piece.Kind == PieceKind.Title ? 26 : 0, 0, index == count - 1 ? 56 : 0);

    public void Translate(string text, string target)
    {
        (_translation, _target) = (text, target);
        PropertyChanged?.Invoke(this, new(null));
    }

    private void Set(ref bool field, bool value)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new(null));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Um capitulo na lista deles: "CHAPTER I" e, se vier logo depois, o nome.</summary>
public sealed record ReaderChapter(ReaderLine First, ReaderLine? Second);
