using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Capture;
using TelaTradutor.Core.Context.Ai;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using TelaTradutor.Tests.Render;

namespace TelaTradutor.Tests;

/// <summary>
/// Desenha as janelas em imagens sem nunca mostra-las na tela (nada aparece para quem esta
/// usando o computador). Uso: --render pasta [area]. Uma imagem por estado, nos dois temas (as do
/// tema Noite comecam com "noite-"), com o numero que o mesmo estado tem nos esbocos da
/// interface. Aqui ficam a lista e o que os desenhos dividem; cada area tem o seu arquivo em Render/.
/// </summary>
public static class RenderPreview
{
    /// <summary>Um tema inteiro de desenhos: onde gravar e como abrir a janela principal.</summary>
    public sealed class Sheet
    {
        private readonly string _folder, _temp;

        public AppTheme Theme { get; }
        /// <summary>Onde ficam as preferencias e os perfis das janelas desenhadas.</summary>
        public string Temp => _temp;
        public DiagnosticsService Diagnostics { get; }

        public Sheet(string folder, string temp, AppTheme theme)
        {
            (_folder, _temp, Theme) = (folder, temp, theme);
            Diagnostics = new DiagnosticsService(temp);
        }

        public void Shot(string name, FrameworkElement element) =>
            Save(element, Path.Combine(_folder, (Theme == AppTheme.Dark ? "noite-" : "") + name + ".png"));

        /// <summary>A janela principal com preferencias proprias, tirada da janela (que nunca e mostrada) para desenhar em memoria.</summary>
        public (MainWindow Window, Border Host) Open(Action<AppSettings>? prepare = null, double width = 940, double height = 600, IAiControl? ai = null)
        {
            var settings = new SettingsService(Path.Combine(_temp, Guid.NewGuid().ToString("N") + ".json"));
            settings.Current.Theme = Theme;
            settings.Current.OnlineConsent = true;
            prepare?.Invoke(settings.Current);
            settings.Save();
            var window = new MainWindow(settings, Diagnostics, quiet: true, ai: ai);
            var host = Detach(window, width, height);
            // O relogio das animacoes so anda depois que algo foi desenhado.
            for (int i = 0; i < 3; i++) { Draw(host); Pump(40); }
            return (window, host);
        }
    }

    public static int Run(string folder, string? only = null)
    {
        Directory.CreateDirectory(folder);
        QuietApp.Start();
        var temp = Path.Combine(Path.GetTempPath(), "tt-render-" + Guid.NewGuid());
        Directory.CreateDirectory(temp);
        try
        {
            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                var sheet = new Sheet(folder, temp, theme);
                // Primeiro o diagnostico: as medicoes inventadas dele aparecem no pe das outras.
                foreach (var (name, draw) in new (string, Action<Sheet>)[]
                {
                    ("diagnostico", DiagnosticsRender.Run), ("componentes", ComponentRender.Run), ("principal", ShellRender.Run), ("abertura", IntroRender.Run), ("historico", HistoryRender.Run), ("contexto", ContextRender.Run),
                    ("ajustes", SettingsRender.Run), ("termos", TermsRender.Run), ("leitor", ReaderRender.Run), ("compacta", CompactRender.Run), ("regiao", RegionRender.Run), ("legendas", CaptionsRender.Run),
                })
                    if (only == null || only == name) draw(sheet);
            }
        }
        finally { Directory.Delete(temp, true); }
        return 0;
    }

    /// <summary>Falas de um jogo inventado, da mais antiga para a mais nova.</summary>
    public static readonly (string Original, string Translation)[] Dialogue =
    {
        ("はじめから", "Novo jogo"),
        ("鍵を手に入れた！", "Você conseguiu a chave!"),
        ("昨日の夜、あの森で不思議な光を見たんだ。", "Ontem à noite, vi uma luz estranha naquela floresta."),
        ("本当に？私も一緒に行っていい？", "Sério? Posso ir com você?"),
        ("もちろん行くよ。でも、夜の森は危ないから気をつけないと。", "Claro que vou. Mas a floresta à noite é perigosa, precisamos tomar cuidado."),
    };

    /// <summary>O programa lendo uma tela de jogo: a fala na caixa de dialogo, o menu e os numeros que nao se traduzem.</summary>
    public static Snapshot Live(int line, int blocks = 12) => new()
    {
        State = EngineState.Running, Message = "Cada texto que aparecer ganha uma legenda.", Blocks = blocks, Translated = blocks - 1, Displayed = blocks - 1,
        Monitor = new MonitorInfo(@"\\.\DISPLAY1", new RectI(0, 0, 1280, 720), true, 1),
        CaptureStatus = "DXGI Desktop Duplication", Device = "GPU (DirectML), modelo preciso", TranslatorName = "Google (gratuito, não oficial)",
        Translator = ServiceHealth.Online,
        Regions = new[]
        {
            new RegionReport(1, new RectI(150, 530, 860, 92), Dialogue[line].Original, Dialogue[line].Translation, "Exibido", null, 0.98f, "ja"),
            new RegionReport(2, new RectI(150, 470, 170, 40), "ユキ", "Yuki", "Exibido", null, 0.97f, "ja"),
            new RegionReport(3, new RectI(70, 70, 200, 34), "メニュー", "Menu", "Exibido", null, 0.96f, "ja"),
            new RegionReport(4, new RectI(70, 134, 150, 34), "もちもの", "Itens", "Exibido", null, 0.95f, "ja"),
            new RegionReport(5, new RectI(70, 198, 170, 34), "セーブする", "Salvar", "Não exibido", "Sem espaço", 0.93f, "ja"),
            new RegionReport(6, new RectI(1040, 70, 170, 30), "120 / 300", null, "Rejeitado", "Só números", 0.99f, null),
            new RegionReport(7, new RectI(1040, 134, 120, 30), "LV 12", null, "Rejeitado", "Texto curto demais", 0.74f, null),
        },
    };

    /// <summary>O que estaria atras das janelas que ficam por cima do jogo.</summary>
    public static readonly Brush Game = new SolidColorBrush(Color.FromRgb(0x8B, 0x91, 0xA8));

    /// <summary>
    /// Poe o conteudo da janela (que nunca e mostrada) numa folha do tamanho pedido, desenhavel em
    /// memoria. A folha continua sendo da janela: letra, cores e troca de tema chegam por ela.
    /// Sem fundo indicado, fica o do tema.
    /// </summary>
    public static Border Detach(Window window, double width, double height, Brush? backdrop = null)
    {
        var root = (FrameworkElement)window.Content;
        // Os nomes do XAML continuam valendo: as animacoes usam as referencias diretas.
        window.Content = null;
        var host = new Border { Child = root, Width = width, Height = height, UseLayoutRounding = true, SnapsToDevicePixels = true };
        if (backdrop != null) host.Background = backdrop;
        else host.SetResourceReference(Border.BackgroundProperty, "Fundo");
        window.Content = host;
        return host;
    }

    public static void Pump(int milliseconds) => QuietApp.Pump(milliseconds);

    public static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(element.Width, element.Height));
        element.Arrange(new Rect(0, 0, element.Width, element.Height));
        element.UpdateLayout();
    }

    public static BitmapSource Draw(FrameworkElement element)
    {
        Layout(element);
        var bitmap = new RenderTargetBitmap((int)element.Width, (int)element.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        bitmap.Freeze();
        return bitmap;
    }

    private static void Save(FrameworkElement element, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Draw(element)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
