using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using TelaTradutor.App;
using TelaTradutor.Core.Reading;
using static TelaTradutor.Tests.RenderPreview;

namespace TelaTradutor.Tests.Render;

/// <summary>O Leitor: o convite, a leitura em varios tamanhos e larguras, os cartoes que descem dos botoes e o que da errado.</summary>
internal static class ReaderRender
{
    public static void Run(Sheet sheet)
    {
        // As leituras voltam para esta thread, como no programa aberto.
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try { Draw(sheet); }
        finally { SynchronizationContext.SetSynchronizationContext(null); }
    }

    private static void Draw(Sheet sheet)
    {
        var fake = new FakeReader();
        var (window, host) = sheet.Open(ShellRender.Game);
        var page = Open(window, fake);
        void Shot(string name)
        {
            Pump(420);
            sheet.Shot(name, host);
        }
        T Named<T>(string name) => (T)page.FindName(name);
        Shot("leitor-1");

        var shelf = new Shelf(Path.Combine(sheet.Temp, "leituras.json"));
        shelf.Keep(new ShelfItem(@"C:\Livros\kokoro.epub", "こころ", 40, 101));
        shelf.Keep(new ShelfItem(@"C:\Livros\the-count-of-monte-cristo.epub", "The Count of Monte Cristo, Illustrated, Volume One of the Complete and Unabridged English Edition", 12, 101));
        shelf.Keep(new ShelfItem(@"C:\Livros\alice.epub", "Alice’s Adventures in Wonderland", 73, 101));
        (window, host) = sheet.Open(ShellRender.Game);
        page = Open(window, fake);
        Shot("leitor-2");
        _ = page.OpenAsync(@"C:\nao\existe.epub");
        Shot("leitor-erro");

        var path = Path.Combine(sheet.Temp, "Alice's Adventures in Wonderland.txt");
        File.WriteAllText(path, FakeReader.Text());
        void Load()
        {
            _ = page.OpenAsync(path);
            for (int i = 0; i < 6; i++) { Pump(80); Layout(host); }
        }
        fake.Holds = new TaskCompletionSource();
        fake.Coming = new Core.Translation.Local.PackProgress(Core.Translation.Local.LanguagePack.All.First(p => p.Source == "ja"), 42, 100);
        Load();
        Shot("leitor-baixando");
        fake.Coming = null;
        fake.Holds.SetResult();
        fake.Holds = null;
        Pump(300);
        Layout(host);
        Shot("leitor-3");

        var list = Named<ListBox>("Pages");
        ((ReaderLine)list.Items[3]).Open = true;
        ((ReaderLine)list.Items[4]).Speaking = true;
        Field.SetLit(Named<Button>("Listen"), true);
        App.Icon.SetGlyph(Named<Button>("Listen"), "parar");
        Pump(100);
        Layout(host);
        Shot("leitor-4");
        ((ReaderLine)list.Items[4]).Speaking = false;
        Field.SetLit(Named<Button>("Listen"), false);
        App.Icon.SetGlyph(Named<Button>("Listen"), "som");
        Named<Notice>("Notice").Say("O Windows não tem uma voz em português. Baixe uma em Configurações > Hora e idioma > Fala.", problem: true);
        Shot("leitor-sem-voz");

        // Os cartoes ficam em janelas proprias: aqui sao desenhados sozinhos.
        foreach (var (name, popup) in new[] { ("letra", "TypeSheet"), ("capitulos", "ChapterSheet") })
        {
            var sheetOf = Named<Popup>(popup);
            var body = (System.Windows.FrameworkElement)sheetOf.Child;
            sheetOf.Child = null;
            var frame = new Border { Child = body, Width = 380, Height = 420 };
            frame.SetResourceReference(Border.BackgroundProperty, "Base");
            Layout(frame);
            Pump(400);
            sheet.Shot("leitor-" + name, frame);
        }

        foreach (var (name, size, serif, spacing, both, width, height) in new[] { ("leitor-grande", 28.0, true, 2, false, 800.0, 540.0), ("leitor-dois", 16.0, true, 0, true, 1500.0, 900.0) })
        {
            (window, host) = sheet.Open(s => (s.ReaderSize, s.ReaderSerif, s.ReaderSpacing, s.ReaderBoth) = (size, serif, spacing, both), width, height);
            page = Open(window, fake);
            Load();
            Shot(name);
        }
    }

    private static ReaderPage Open(MainWindow window, FakeReader fake)
    {
        window.ReaderParts = fake.Tools;
        window.Navigate(ShellPage.Reader);
        return (ReaderPage)((ContentControl)window.FindName("Host")).Content;
    }
}
