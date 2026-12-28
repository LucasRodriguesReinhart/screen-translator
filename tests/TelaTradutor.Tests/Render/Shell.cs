using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TelaTradutor.App;
using TelaTradutor.Core;
using TelaTradutor.Core.Pipeline;
using TelaTradutor.Core.Translation;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>A janela inteira na pagina Traduzir, em cada estado, e a pagina Nomes e contexto.</summary>
internal static class ShellRender
{
    public static void Run(Sheet sheet)
    {
        var (window, host) = sheet.Open();
        Pump(500);
        sheet.Shot("principal-1", host);

        window.AskConsent();
        Pump(600);
        sheet.Shot("principal-6", host);
        window.CloseConsent(false);

        window.Show(Snapshot.Idle(EngineState.Starting, "Carregando o reconhecimento de texto..."));
        Pump(600);
        sheet.Shot("principal-3", host);

        // O motor nao ligou.
        window.Show(Snapshot.Idle(EngineState.Error, "O Windows não permitiu excluir as legendas da captura (exige Windows 10 versão 2004 ou mais nova)."));
        Pump(600);
        sheet.Shot("principal-11", host);
        window.Show(Snapshot.Idle(EngineState.Off, ""));

        // Outra luz: tudo o que acende troca junto (a Azul e a das outras imagens).
        foreach (var accent in Enum.GetValues<AccentColor>().Where(a => a != AccentColor.Blue))
        {
            ThemeManager.Apply(sheet.Theme, accent);
            Pump(500);
            sheet.Shot(accent == AccentColor.Coral ? "principal-8" : "luz-" + accent.ToString().ToLowerInvariant(), host);
        }
        ThemeManager.Apply(sheet.Theme, AccentColor.Blue);

        window.Navigate(ShellPage.Context);
        Pump(500);
        sheet.Shot("contexto-1", host);

        // Ao vivo, lendo uma janela de jogo do japones para o portugues.
        var (live, liveHost) = sheet.Open(Game);
        Pump(200);
        Talk(live);
        Pump(1100);
        sheet.Shot("principal-2", liveHost);

        live.Show(Live(4) with { State = EngineState.Paused, Message = "Pausado: janela sensível em foco (Banco). A tradução volta quando ela sair." });
        Pump(600);
        sheet.Shot("principal-10", liveHost);

        live.Show(Live(4) with
        {
            Translator = ServiceHealth.Offline, TranslatorError = "Google: sem conexão. Verifique a internet.", Displayed = 0,
            Regions = Live(4).Regions.Select(r => r with { Status = "Falhou" }).ToArray(),
        });
        Pump(600);
        sheet.Shot("principal-5", liveHost);

        // Legendas escondidas.
        live.Show(Live(4));
        ((Button)live.FindName("Captions")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        live.Show(Live(4));
        // A linha acesa do pe (0,7 s) corre de novo: aqui nao ha sessao, e o botao passou pelo estado desligado.
        Pump(1000);
        sheet.Shot("principal-12", liveHost);

        // Uma regiao marcada, desligado.
        var (_, regionHost) = sheet.Open(s => (s.CaptureMode, s.Region) = (CaptureMode.Region, new[] { 320, 180, 1280, 420 }));
        Pump(500);
        sheet.Shot("principal-4", regionHost);

        // A menor janela permitida, ao vivo: o aperto maior para os textos.
        var (small, smallHost) = sheet.Open(Game, 800, 540);
        Pump(200);
        Talk(small);
        Pump(1100);
        sheet.Shot("principal-7", smallHost);
    }

    internal static void Game(AppSettings s) =>
        (s.CaptureMode, s.WindowTitle, s.WindowProcess, s.SourceLanguage) = (CaptureMode.Window, "Jogo de teste", "jogo-de-teste", "ja");

    /// <summary>As falas chegam uma depois da outra, como no jogo.</summary>
    internal static void Talk(MainWindow window)
    {
        for (int line = 0; line < Dialogue.Length; line++)
        {
            window.Show(Live(line));
            Pump(60);
        }
    }
}
