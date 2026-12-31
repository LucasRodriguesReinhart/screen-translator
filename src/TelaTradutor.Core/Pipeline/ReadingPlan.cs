using TelaTradutor.Core.Ocr;

namespace TelaTradutor.Core.Pipeline;

/// <summary>
/// Em que ordem ler uma pagina cheia. As linhas de um mesmo paragrafo ou balao vao juntas, para a traducao de cada um aparecer
/// inteira e assim que ele fica pronto: primeiro o meio da tela, de cima para baixo, e depois os menus dos lados.
/// </summary>
public static class ReadingPlan
{
    /// <param name="stretch">Quantas linhas ler por vez. A primeira leva tem a metade: e a que a pessoa esta esperando.</param>
    /// <param name="known">As caixas ja lidas antes: saem na hora, entao vao todas na primeira leva.</param>
    public static List<List<DetectedBox>> Order(IReadOnlyList<DetectedBox> boxes, RectI area, int stretch, Func<DetectedBox, bool>? known = null)
    {
        var plan = new List<List<DetectedBox>>();
        if (boxes.Count == 0) return plan;
        var clusters = Clusters(boxes);
        var ready = known == null ? new() : clusters.Where(c => c.All(known)).ToList();
        var next = ready.SelectMany(c => c).ToList();
        int room = Math.Max(1, stretch / 2);
        foreach (var cluster in clusters.Except(ready).OrderBy(c => Aside(c, area)).ThenBy(c => c.Min(b => b.Box.Bounds.Y)))
        {
            if (room <= 0 || room < cluster.Count / 2)
            {
                if (next.Count > 0) plan.Add(next);
                (next, room) = (new(), stretch);
            }
            next.AddRange(cluster);
            room -= cluster.Count;
        }
        if (next.Count > 0) plan.Add(next);
        return plan;
    }

    /// <summary>Um menu ou uma coluna do lado, e nao o texto que se esta lendo.</summary>
    private static bool Aside(List<DetectedBox> cluster, RectI area)
    {
        int left = cluster.Min(b => b.Box.Bounds.X), right = cluster.Max(b => b.Box.Bounds.Right);
        return right < area.X + area.W / 4 || left > area.Right - area.W / 4;
    }

    /// <summary>Caixas tao perto umas das outras que podem ser o mesmo texto (as distancias do agrupador, com folga).</summary>
    private static List<List<DetectedBox>> Clusters(IReadOnlyList<DetectedBox> boxes)
    {
        var owner = Enumerable.Range(0, boxes.Count).ToArray();
        int Root(int i) { while (owner[i] != i) i = owner[i] = owner[owner[i]]; return i; }
        for (int i = 0; i < boxes.Count; i++)
        {
            var a = boxes[i].Box.Bounds;
            for (int j = i + 1; j < boxes.Count; j++)
            {
                var b = boxes[j].Box.Bounds;
                int size = Math.Min(Math.Min(a.W, a.H), Math.Min(b.W, b.H));
                // Em pe, as colunas de uma fala ficam lado a lado; deitadas, as linhas ficam uma embaixo da outra.
                if (a.Inflate(size * 3 / 4, size * 3 / 4).Intersects(b)) owner[Root(i)] = Root(j);
            }
        }
        return Enumerable.Range(0, boxes.Count).GroupBy(Root).Select(g => g.Select(i => boxes[i]).ToList()).ToList();
    }
}
