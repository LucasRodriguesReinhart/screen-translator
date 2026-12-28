using System.Windows;
using System.Windows.Media;

namespace TelaTradutor.App;

/// <summary>
/// Os icones da marca LN STUDIOS: caixa de 24, traco de 3, so retas, diagonais com a
/// inclinacao do N. Cada um tem a base (cor do texto) e a parte de luz, a unica que acende.
/// Os nomes sao os do pacote da marca.
/// </summary>
public static class Icons
{
    public sealed record Drawing(Geometry Base, Geometry? Light)
    {
        private readonly Dictionary<double, GuidelineSet> _guides = new();

        /// <summary>
        /// As retas verticais e horizontais do desenho, na escala pedida: com elas o WPF encosta cada borda
        /// num pixel inteiro (sem isso os icones de 20 e de 16 saem borrados).
        /// </summary>
        public GuidelineSet Guides(double scale)
        {
            if (_guides.TryGetValue(scale, out var guides)) return guides;
            var (xs, ys) = (new SortedSet<double>(), new SortedSet<double>());
            foreach (var shape in Light == null ? new[] { Base } : new[] { Base, Light })
                foreach (var figure in PathGeometry.CreateFromGeometry(shape).Figures)
                {
                    var points = new List<Point> { figure.StartPoint };
                    foreach (var segment in figure.Segments)
                        if (segment is PolyLineSegment many) points.AddRange(many.Points);
                        else if (segment is LineSegment one) points.Add(one.Point);
                    for (int i = 0; i < points.Count; i++)
                    {
                        var (a, b) = (points[i], points[(i + 1) % points.Count]);
                        if (Math.Abs(a.X - b.X) < .001 && a.Y != b.Y) xs.Add(a.X * scale);
                        if (Math.Abs(a.Y - b.Y) < .001 && a.X != b.X) ys.Add(a.Y * scale);
                    }
                }
            guides = new GuidelineSet(xs.ToArray(), ys.ToArray());
            guides.Freeze();
            return _guides[scale] = guides;
        }
    }

    private static readonly Dictionary<string, (string Base, string Light)> Paths = new()
    {
        ["ajustes"] = ("M2 5.5h9.5v3h-9.5zM18.5 5.5h3.5v3h-3.5zM2 15.5h3.5v3h-3.5zM12.5 15.5h9.5v3h-9.5z", "M12.5 2.5h5v9h-5zM6.5 12.5h5v9h-5z"),
        ["amigos"] = ("M4 2.5h6.5v6.5h-6.5zM2 11.5h10.5v10.5h-10.5z", "M15.5 6h5v5h-5zM15 13.5h7v8.5h-7z"),
        ["ampliar"] = ("M2 11L2 22L13 22L13 19L5 19L5 11Z", "M11 5L19 5L19 13L22 13L22 2L11 2Z"),
        ["aviso"] = ("M8.6 2L15.4 2L19 6.6L19 13.6L22 17.5L2 17.5L5 13.6L5 6.6Z", "M8.8 19.4h6.4v3h-6.4z"),
        ["baixar"] = ("M2 14.5L2 22L22 22L22 14.5L19 14.5L19 19L5 19L5 14.5Z", "M10.5 1.5h3v6.5h-3zM5.8 8L18.2 8L12 16Z"),
        ["controle"] = ("M4.4 4.5L19.6 4.5L23.2 19.5L18.6 19.5L15.1 15L8.9 15L5.4 19.5L0.8 19.5ZM7 6.8v1.9h-1.9v2.1h1.9v1.9h2.1v-1.9h1.9v-2.1h-1.9v-1.9zM14 7.2v5h5v-5z", "M14.9 8.1h3.2v3.2h-3.2z"),
        ["conversa"] = ("M2 2L22 2L22 17L9 17L9 14L19 14L19 5L5 5L5 17.3L9 12.2L9 17L5.1 22L2 22Z", "M8 8h8v3h-8z"),
        ["convidar"] = ("M4 2.5h6.5v6.5h-6.5zM2 11.5h10.5v10.5h-10.5z", "M17 5L20 5L20 8L23 8L23 11L20 11L20 14L17 14L17 11L14 11L14 8L17 8Z"),
        ["evento"] = ("M2 4h20v18h-20zM5 7v12h14v-12zM6.4 1.2h3v2.8h-3zM14.6 1.2h3v2.8h-3z", "M11 11h5.8v5.8h-5.8z"),
        ["itens"] = ("M2 2h8.6v8.6h-8.6zM2 13.4h8.6v8.6h-8.6zM13.4 13.4h8.6v8.6h-8.6z", "M13.4 2h8.6v8.6h-8.6z"),
        ["jogar"] = ("M2 2L2 22L22 22L22 19L5 19L5 2Z", "M8.6 2L17.9 9L8.6 16Z"),
        ["local"] = ("M2 2L2 22L22 22L22 19L5 19L5 2Z", "M8.6 2L19.4 2L19.4 9L14 16L8.6 9ZM12.2 4.8v3.6h3.6v-3.6z"),
        ["loja"] = ("M3 13.6L3 22L21 22L21 13.6L18 13.6L18 19L6 19L6 13.6ZM10.5 13.6h3v5.4h-3z", "M5.1 2L18.9 2L22.4 6.5L22.4 11.2L1.6 11.2L1.6 6.5Z"),
        ["missao"] = ("M3 2L3 22L13 22L13 19L6 19L6 2Z", "M9 2L22 2L17.4 8L22 14L9 14Z"),
        ["pausar"] = ("M2 2L2 22L22 22L22 19L5 19L5 2Z", "M8.6 2h4v14h-4zM15.6 2h4v14h-4z"),
        ["ranking"] = ("M2 2L2 22L22 22L22 19L5 19L5 2Z", "M8 11h3.6v5h-3.6zM13.2 6.5h3.6v9.5h-3.6zM18.4 2h3.6v14h-3.6z"),
        ["sair"] = ("M12 2L2 2L2 22L12 22L12 19L5 19L5 5L12 5Z", "M8 10.5h6.5v3h-6.5zM14.5 5.8L22.5 12L14.5 18.2Z"),
        ["som"] = ("M2 8.4L6.2 8.4L11.6 1.5L11.6 22.5L6.2 15.6L2 15.6Z", "M14.4 8h3v8h-3zM19 4.2h3v15.6h-3z"),
        ["tempo"] = ("M2 2h20v20h-20zM5 5v14h14v-14z", "M9 7L9 15L17 15L17 12L12 12L12 7Z"),
        ["vitoria"] = ("M2 18.6h20v3.2h-20z", "M2 3.6L7 10L12 3.6L17 10L22 3.6L22 15.6L2 15.6Z"),
        ["tela"] = ("M2 2L22 2L22 16L2 16ZM5 5L5 13L19 13L19 5ZM6 19L18 19L18 22L6 22Z", "M8 7.5L16 7.5L16 10.5L8 10.5Z"),
        ["janela"] = ("M2 6L5 6L5 19L19 19L19 6L22 6L22 22L2 22Z", "M2 2L22 2L22 7.5L2 7.5Z"),
        ["regiao"] = ("M2 2L9 2L9 5L5 5L5 9L2 9ZM15 2L22 2L22 9L19 9L19 5L15 5ZM2 15L5 15L5 19L9 19L9 22L2 22ZM19 15L22 15L22 22L15 22L15 19L19 19Z", "M9 9L15 9L15 15L9 15Z"),
        ["fechar"] = ("M16.25 4L20.04 4L7.75 20L3.96 20Z", "M3.96 4L7.75 4L20.04 20L16.25 20Z"),
        ["minimizar"] = ("M4 17L20 17L20 20L4 20Z", ""),
        ["reduzir"] = ("M2 13L11 13L11 22L8 22L8 16L2 16Z", "M13 2L16 2L16 8L22 8L22 11L13 11Z"),
        ["seta-direita"] = ("M3 10.5L15 10.5L15 13.5L3 13.5Z", "M14 5.8L22 12L14 18.2Z"),
        ["seta-esquerda"] = ("M9 10.5L21 10.5L21 13.5L9 13.5Z", "M10 5.8L2 12L10 18.2Z"),
        ["seta-baixo"] = ("M10.5 3L13.5 3L13.5 15L10.5 15Z", "M5.8 14L18.2 14L12 22Z"),
        ["seta-cima"] = ("M10.5 9L13.5 9L13.5 21L10.5 21Z", "M5.8 10L18.2 10L12 2Z"),
        ["v-baixo"] = ("M4.01 6.8L7.8 6.8L12 12.27L16.2 6.8L19.99 6.8L12 17.2Z", ""),
        ["v-cima"] = ("M4.01 17.2L7.8 17.2L12 11.73L16.2 17.2L19.99 17.2L12 6.8Z", ""),
        ["v-direita"] = ("M6.8 4.01L6.8 7.8L12.27 12L6.8 16.2L6.8 19.99L17.2 12Z", ""),
        ["v-esquerda"] = ("M17.2 4.01L17.2 7.8L11.73 12L17.2 16.2L17.2 19.99L6.8 12Z", ""),
        ["olho"] = ("M9.81 18L14.19 18L22 12L14.19 6L9.81 6L2 12ZM15 15L9 15L9 9L15 9Z", "M10.4 10.4L13.6 10.4L13.6 13.6L10.4 13.6Z"),
        ["olho-cortado"] = ("M22 12L14.19 6L10.68 6L12.99 9L15 9L15 11.62L17.78 15.24ZM13.32 18L11.01 15L9 15L9 12.38L6.22 8.76L2 12L9.81 18Z", "M2.43 2L6.21 2L21.57 22L17.79 22Z"),
        ["copiar"] = ("M2 2L15.4 2L15.4 5L5 5L5 15.4L2 15.4Z", "M8.6 8.6L22 8.6L22 22L8.6 22Z"),
        ["buscar"] = ("M2 14L12.11 14L12.88 15L15 15L15 12.84L14 11.54L14 2L2 2ZM5 11L5 5L11 5L11 11Z", "M18.25 22L22.04 22L14 11.54L14 14L12.11 14Z"),
        ["lixeira"] = ("M4.5 10.3L7.5 10.3L7.5 19L16.5 19L16.5 10.3L19.5 10.3L19.5 22L4.5 22ZM10.5 10.3L13.5 10.3L13.5 16.2L10.5 16.2Z", "M2 4.5L9 4.5L9 2L15 2L15 4.5L22 4.5L22 7.5L2 7.5Z"),
        ["adicionar"] = ("M2 2L2 22L22 22L22 19L5 19L5 2Z", "M13.8 2.3L16.8 2.3L16.8 7.5L22 7.5L22 10.5L16.8 10.5L16.8 15.7L13.8 15.7L13.8 10.5L8.6 10.5L8.6 7.5L13.8 7.5Z"),
        ["editar"] = ("M10.11 2L3.17 2L13.3 15.19L20.23 15.19Z", "M22 17.49L15.07 17.49L18.53 22L22 22Z"),
        ["confirmar"] = ("M2.1 11L5.89 11L9.4 15.57L18.29 4L22.07 4L9.4 20.5Z", "M9.4 15.57L18.29 4L22.07 4L9.4 20.5Z"),
        ["mais"] = ("M2 9.6L6.8 9.6L6.8 14.4L2 14.4ZM9.6 9.6L14.4 9.6L14.4 14.4L9.6 14.4Z", "M17.2 9.6L22 9.6L22 14.4L17.2 14.4Z"),
        ["teclado"] = ("M2 2.9L6.8 2.9L6.8 7.7L2 7.7ZM9.6 2.9L14.4 2.9L14.4 7.7L9.6 7.7ZM17.2 2.9L22 2.9L22 7.7L17.2 7.7ZM2 10.5L6.8 10.5L6.8 15.3L2 15.3ZM9.6 10.5L14.4 10.5L14.4 15.3L9.6 15.3ZM17.2 10.5L22 10.5L22 15.3L17.2 15.3Z", "M2 18.1L22 18.1L22 21.1L2 21.1Z"),
        ["tema"] = ("M2 2L2.82 2L18.18 22L2 22ZM5 9.76L12.09 19L5 19Z", "M5.82 2L22 2L22 22L21.18 22Z"),
        ["pasta"] = ("M2 9.3L22 9.3L22 21.5L2 21.5Z", "M2 3L8.5 3L11.19 6.5L2 6.5Z"),
        ["congelar"] = ("M4.07 4.02L12 10.11L19.93 4.02L19.93 7.8L14.46 12L19.93 16.2L19.93 19.98L12 13.89L4.07 19.98L4.07 16.2L9.54 12L4.07 7.8Z", "M10.5 2L13.5 2L13.5 22L10.5 22Z"),
        ["contexto"] = ("M2 2L8 2L8 5L5 5L5 19L8 19L8 22L2 22ZM10.8 2L22 2L22 5L10.8 5ZM10.8 19L18 19L18 22L10.8 22Z", "M10.8 10.5L22 10.5L22 13.5L10.8 13.5Z"),
        ["nomes"] = ("M2 12L7.38 5L22 5L22 19L7.38 19ZM5.78 12L8.85 8L19 8L19 16L8.85 16Z", "M10 10.5L16.2 10.5L16.2 13.5L10 13.5Z"),
        ["chave-api"] = ("M2 7L12 7L12 17L2 17ZM5 10L5 14L9 14L9 10ZM12 10.5L13 10.5L13 13.5L12 13.5Z", "M12 10.5L22 10.5L22 17.5L19.2 17.5L19.2 13.5L17.2 13.5L17.2 17.5L14.4 17.5L14.4 13.5L12 13.5Z"),
        ["idioma"] = ("M2 5L10.5 5L10.5 2L13.5 2L13.5 5L22 5L22 8L2 8Z", "M5.81 10.8L9.59 10.8L12 13.94L14.41 10.8L18.19 10.8L13.89 16.4L18.19 22L14.41 22L12 18.86L9.59 22L5.81 22L10.11 16.4Z"),
        ["cadeado"] = ("M4 11L20 11L20 22L4 22Z", "M6.5 8.2L6.5 2L17.5 2L17.5 8.2L14.5 8.2L14.5 5L9.5 5L9.5 8.2Z"),
    };

    private static readonly Dictionary<string, Drawing> Parsed = new();

    public static IEnumerable<string> Names => Paths.Keys;

    public static Drawing Get(string name)
    {
        if (Parsed.TryGetValue(name, out var drawing)) return drawing;
        var (b, light) = Paths[name];
        return Parsed[name] = new Drawing(Frozen(b), light.Length == 0 ? null : Frozen(light));
    }

    private static Geometry Frozen(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
