using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using TelaTradutor.Core.Translation;
using TelaTradutor.Core.Translation.Local;

namespace TelaTradutor.App;

/// <summary>
/// Os idiomas que este computador traduz sem internet: uma linha por lingua de origem, para a lingua que a pessoa le. Os
/// que faltam baixam sozinhos na primeira vez; aqui da para adiantar isso ou apagar um que nao se usa mais.
/// </summary>
public sealed class LanguageList : StackPanel
{
    private sealed record Row(LangOption Language, TextBlock State, Button Get, Button Remove, ProgressBar Bar);

    private readonly List<Row> _rows = new();
    private LanguagePackStore? _packs;
    private string _target = "";
    private bool _queued;
    /// <summary>Por lingua, o que deu errado no ultimo pedido.</summary>
    private readonly Dictionary<string, string> _failed = new();

    /// <summary>Quantas linguas ja estao no computador, e quantas ha.</summary>
    public event Action<int, int>? Counted;

    /// <summary>O que o motor esta usando agora fecha antes de um idioma ser apagado.</summary>
    internal Action? Release { get; set; }

    public LanguageList()
    {
        Loaded += (_, _) => Follow(true);
        Unloaded += (_, _) => Follow(false);
    }

    internal void Show(LanguagePackStore packs, string target)
    {
        if (_packs == packs && _target == target) return;
        Follow(false);
        (_packs, _target) = (packs, target);
        Build();
        Follow(IsLoaded);
    }

    private void Follow(bool on)
    {
        if (_packs == null) return;
        _packs.Changed -= Later;
        if (!on) return;
        _packs.Changed += Later;
        Refresh();
    }

    /// <summary>O andamento chega de outra thread, centenas de vezes por segundo: uma atualizacao por quadro basta.</summary>
    private void Later()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _queued = false;
            Refresh();
        });
    }

    private void Build()
    {
        Children.Clear();
        _rows.Clear();
        _failed.Clear();
        foreach (var language in LangOption.Sources.Where(l => l.Code != "auto" && LanguagePack.Route(l.Code, _target) is { Count: > 0 }))
        {
            var name = new TextBlock { Text = language.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var state = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            state.SetResourceReference(StyleProperty, "Support");
            var bar = new ProgressBar { Width = 96, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(bar, "Baixando " + language.Name);
            var get = Action("Baixar", "Baixar " + language.Name);
            var remove = Action("Apagar", "Apagar " + language.Name);
            var row = new Row(language, state, get, remove, bar);
            get.Click += (_, _) => Download(row);
            remove.Click += (_, _) => Delete(row);
            var line = new DockPanel { Height = 48, Margin = new Thickness(0, 0, 16, 0) };
            foreach (var right in new FrameworkElement[] { get, remove, bar, state })
            {
                DockPanel.SetDock(right, Dock.Right);
                line.Children.Add(right);
            }
            line.Children.Add(name);
            var box = new Border { Child = line, BorderThickness = new Thickness(0, _rows.Count == 0 ? 0 : 1, 0, 0), Margin = new Thickness(0, 0, -16, 0) };
            box.SetResourceReference(Border.BorderBrushProperty, "Linha");
            Children.Add(box);
            _rows.Add(row);
        }
        Refresh();
    }

    private static Button Action(string text, string name)
    {
        var button = new Button { Content = text, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "LinkButton");
        AutomationProperties.SetName(button, name);
        return button;
    }

    private void Refresh()
    {
        if (_packs is not { } packs) return;
        int ready = 0;
        foreach (var row in _rows)
        {
            var route = LanguagePack.Route(row.Language.Code, _target)!;
            var missing = route.Where(p => !packs.Has(p)).ToList();
            var going = route.Select(packs.ProgressOf).OfType<PackProgress>().ToList();
            bool here = missing.Count == 0;
            if (here) (ready, _) = (ready + 1, _failed.Remove(row.Language.Code));
            string? failed = _failed.GetValueOrDefault(row.Language.Code);
            row.State.Text = going.Count > 0 ? "" : failed ?? (here ? packs.IsBundled(route[0]) ? "Já vem com o programa" : "Pronto" : $"{missing.Sum(p => p.DownloadBytes) / 1e6:F0} MB");
            row.State.ToolTip = failed;
            row.Bar.Visibility = going.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (going.Count > 0) row.Bar.Value = going.Average(p => p.Share);
            row.Get.Visibility = !here && going.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            row.Get.Content = failed != null ? "Tentar de novo" : "Baixar";
            row.Remove.Visibility = here && !packs.IsBundled(route[0]) ? Visibility.Visible : Visibility.Collapsed;
        }
        Counted?.Invoke(ready, _rows.Count);
    }

    private async void Download(Row row)
    {
        _failed.Remove(row.Language.Code);
        var (packs, route) = (_packs!, LanguagePack.Route(row.Language.Code, _target)!);
        string? failed = null;
        try
        {
            foreach (var pack in route) await packs.EnsureAsync(pack);
        }
        catch (TranslationException ex) { failed = ex.Message.Split(". ")[0].TrimEnd('.'); }
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (failed != null) _failed[row.Language.Code] = failed;
            Refresh();
        });
    }

    /// <summary>So o par desta lingua: o que leva do ingles para a lingua da pessoa serve a todas as outras.</summary>
    private void Delete(Row row)
    {
        Release?.Invoke();
        if (!_packs!.Remove(LanguagePack.Route(row.Language.Code, _target)![0])) _failed[row.Language.Code] = "Em uso agora";
        Refresh();
    }
}
