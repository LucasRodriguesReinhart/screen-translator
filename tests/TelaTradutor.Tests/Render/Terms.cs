using System.Windows;
using TelaTradutor.App;
using TelaTradutor.Core;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>A folha dos termos por cima da janela: a pergunta, na janela comum e na menor, e um dos textos.</summary>
internal static class TermsRender
{
    public static void Run(Sheet sheet)
    {
        foreach (var (name, width, height) in new[] { ("termos-1", 980.0, 660.0), ("termos-2", 800.0, 540.0) })
        {
            var (window, host) = sheet.Open(s => s.AgreedTerms = 0, width, height);
            window.AskTerms();
            Pump(900);
            sheet.Shot(name, host);
            if (name != "termos-1") continue;
            ((LegalLayer)window.FindName("Terms")).Read(Legal.Document.Privacy);
            Pump(700);
            sheet.Shot("termos-3", host);
        }
    }
}
