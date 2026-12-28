using System.ComponentModel;
using System.Windows.Threading;
using TelaTradutor.Core.Context;

namespace TelaTradutor.App;

public enum RowState { Shown, Editing, Removed }

/// <summary>
/// Uma linha das listas de Nomes e contexto. O desenho dela so nasce quando chega perto do que esta a
/// vista (Body deixa de ser nulo): a pagina rola inteira, e uma lista de centenas de nomes abriria devagar.
/// </summary>
public abstract class ContextRow : INotifyPropertyChanged
{
    private RowState _state;
    private string? _problem;
    private bool _near;

    public event PropertyChangedEventHandler? PropertyChanged;

    public object? Body => _near ? this : null;
    public RowState State { get => _state; set { if (value != _state) { _state = value; Tell(nameof(State)); } } }
    /// <summary>Por que a mudanca nao foi guardada.</summary>
    public string? Problem { get => _problem; set { if (value != _problem) { _problem = value; Tell(nameof(Problem)); } } }

    public void ComeNear()
    {
        if (_near) return;
        _near = true;
        Tell(nameof(Body));
    }

    protected void Tell(string property) => PropertyChanged?.Invoke(this, new(property));
}

/// <summary>Um nome guardado. NewSource, NewTarget e Common sao o que esta sendo editado.</summary>
public sealed class TermRow : ContextRow
{
    private readonly Action<TermRow, Gender> _who;
    private readonly string? _read;
    private Term _term;

    public TermRow(Term term, Action<TermRow, Gender> who, string? read) => (_term, _who, _read) = (term, who, read);

    public Term Term
    {
        get => _term;
        set
        {
            if (value == _term) return;
            _term = value;
            foreach (var property in new[] { nameof(Source), nameof(Language), nameof(Target), nameof(Who), nameof(EditName), nameof(RemoveName), nameof(WhoName) }) Tell(property);
        }
    }

    public string Source => _term.Source;
    /// <summary>O idioma de Source, que escolhe a letra dele.</summary>
    public string? Language => Letters.LanguageOf(Source, _read);
    public string Target => _term.Target;
    /// <summary>A opcao de "Quem e": escolher grava na hora.</summary>
    public int Who
    {
        get => (int)_term.Gender;
        set { if (value != Who) _who(this, (Gender)value); }
    }

    public string NewSource { get; set; } = "";
    public string NewTarget { get; set; } = "";
    public bool Common { get; set; }
    /// <summary>Removido: quando a linha some.</summary>
    public DispatcherTimer? Expiry { get; set; }
    /// <summary>Qual dos dois campos recebe o foco ao abrir a edicao.</summary>
    public bool FromSource { get; private set; }

    public string EditName => $"{Source}, na tradução {Target}. Editar";
    public string RemoveName => "Remover " + Source;
    public string WhoName => "Quem é " + Source;

    public void Edit(bool source)
    {
        (NewSource, NewTarget, Common, FromSource, Problem) = (Source, Target, _term.CommonWord, source, null);
        State = RowState.Editing;
    }
}

/// <summary>Uma palavra que parece nome. Text e a grafia proposta, ou a que a pessoa escreveu por cima.</summary>
public sealed class SuggestionRow : ContextRow
{
    private Suggestion _suggestion;
    private string? _text;

    public SuggestionRow(Suggestion suggestion, string? read) => (_suggestion, Language) = (suggestion, Letters.LanguageOf(suggestion.Source, read));

    public Suggestion Suggestion
    {
        get => _suggestion;
        set
        {
            if (value == _suggestion) return;
            _suggestion = value;
            foreach (var property in new[] { nameof(Text), nameof(Times), nameof(Hint) }) Tell(property);
        }
    }

    public string Source => _suggestion.Source;
    public string? Language { get; }
    public string Text { get => _text ?? _suggestion.Proposal; set { _text = value.Trim() is { Length: > 0 } text && text != _suggestion.Proposal ? text : null; Tell(nameof(Text)); } }
    /// <summary>O que esta sendo escrito na correcao aberta.</summary>
    public string Draft { get; set; } = "";
    public string Times => _suggestion.Seen.ToString();
    public string Hint => _suggestion.InUse ? "Já vale nesta sessão. Clique para corrigir." : "Clique para corrigir antes de guardar.";
    public string EditName => $"{Source}, na tradução {Text}. Corrigir";
    public string KeepName => $"Guardar {Source}";
    public string DismissName => $"Dispensar {Source}";

    public void Edit()
    {
        (Draft, Problem) = (Text, null);
        State = RowState.Editing;
    }
}
