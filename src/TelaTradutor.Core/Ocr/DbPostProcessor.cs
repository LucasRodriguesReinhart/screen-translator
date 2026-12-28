namespace TelaTradutor.Core.Ocr;

/// <summary>
/// Pos-processamento do detector DB: mapa de probabilidade -> caixas inclinadas.
/// Equivale ao DBPostProcess do PaddleOCR (componentes conexos, retangulo de area
/// minima, pontuacao media e expansao "unclip"), sem depender de OpenCV.
/// </summary>
public static class DbPostProcessor
{
    public static List<DetectedBox> Extract(ReadOnlySpan<float> prob, int width, int height,
        float threshold, float boxThreshold, float unclipRatio, int maxCandidates = 3000)
    {
        var labels = new int[width * height];
        var parent = new List<int> { 0 };

        int Find(int a)
        {
            while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; }
            return a;
        }
        int Union(int a, int b)
        {
            a = Find(a); b = Find(b);
            if (a == b) return a;
            if (a < b) { parent[b] = a; return a; }
            parent[a] = b; return b;
        }

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (prob[i] <= threshold) continue;
                int label = 0;
                if (x > 0 && labels[i - 1] != 0) label = labels[i - 1];
                if (y > 0)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx;
                        if (nx < 0 || nx >= width) continue;
                        int n = labels[i - width + dx];
                        if (n == 0) continue;
                        label = label == 0 ? n : Union(label, n);
                    }
                }
                if (label == 0) { label = parent.Count; parent.Add(label); }
                labels[i] = label;
            }
        }

        // Pontos extremos de cada linha por componente bastam para o fecho convexo.
        var comps = new Dictionary<int, Component>();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                if (labels[i] == 0) continue;
                int root = Find(labels[i]);
                if (!comps.TryGetValue(root, out var c)) comps[root] = c = new Component(y);
                c.Add(x, y);
            }
        }

        var boxes = new List<DetectedBox>();
        foreach (var c in comps.Values.OrderByDescending(c => c.Count).Take(maxCandidates))
        {
            if (c.Count < 4) continue;
            var hull = ConvexHull(c.Points());
            if (hull.Count < 3) continue;
            var rect = MinAreaRect(hull);
            if (Math.Min(rect.Width, rect.Height) < 3) continue;
            float score = MeanScore(prob, width, height, rect);
            if (score < boxThreshold) continue;

            float d = rect.Width * rect.Height * unclipRatio / (2 * (rect.Width + rect.Height));
            var expanded = rect with { Width = rect.Width + 2 * d, Height = rect.Height + 2 * d };
            if (Math.Min(expanded.Width, expanded.Height) < 5) continue;
            boxes.Add(new DetectedBox(expanded, score));
        }
        return boxes;
    }

    private sealed class Component
    {
        private readonly int _top;
        private readonly List<(int Min, int Max)> _rows = new();
        public int Count;

        public Component(int top) => _top = top;

        public void Add(int x, int y)
        {
            int row = y - _top;
            while (_rows.Count <= row) _rows.Add((int.MaxValue, int.MinValue));
            var r = _rows[row];
            _rows[row] = (Math.Min(r.Min, x), Math.Max(r.Max, x));
            Count++;
        }

        public List<(float X, float Y)> Points()
        {
            var list = new List<(float, float)>(_rows.Count * 4);
            for (int i = 0; i < _rows.Count; i++)
            {
                var (min, max) = _rows[i];
                if (min > max) continue;
                float y = _top + i;
                // Cantos do pixel, para a caixa cobrir o pixel inteiro.
                list.Add((min, y)); list.Add((min, y + 1));
                list.Add((max + 1, y)); list.Add((max + 1, y + 1));
            }
            return list;
        }
    }

    public static List<(float X, float Y)> ConvexHull(List<(float X, float Y)> pts)
    {
        pts.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        if (pts.Count < 3) return pts;
        static float Cross((float X, float Y) o, (float X, float Y) a, (float X, float Y) b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<(float X, float Y)>(pts.Count);
        foreach (var p in pts)
        {
            while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        int lower = hull.Count + 1;
        for (int i = pts.Count - 2; i >= 0; i--)
        {
            var p = pts[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    public static RotatedBox MinAreaRect(List<(float X, float Y)> hull)
    {
        float best = float.MaxValue;
        RotatedBox result = default;
        for (int i = 0; i < hull.Count; i++)
        {
            var a = hull[i];
            var b = hull[(i + 1) % hull.Count];
            float ex = b.X - a.X, ey = b.Y - a.Y;
            float len = MathF.Sqrt(ex * ex + ey * ey);
            if (len < 1e-6f) continue;
            ex /= len; ey /= len;
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            foreach (var p in hull)
            {
                float u = p.X * ex + p.Y * ey;
                float v = -p.X * ey + p.Y * ex;
                if (u < minU) minU = u;
                if (u > maxU) maxU = u;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
            float w = maxU - minU, h = maxV - minV;
            // Prefere a solucao alinhada aos eixos quando as areas empatam.
            float area = w * h * (Math.Abs(ex) > 0.999f || Math.Abs(ey) > 0.999f ? 0.98f : 1f);
            if (area >= best) continue;
            best = area;
            float cu = (minU + maxU) / 2, cv = (minV + maxV) / 2;
            result = Normalize(cu * ex - cv * ey, cu * ey + cv * ex, w, h, MathF.Atan2(ey, ex));
        }
        return result;
    }

    private static RotatedBox Normalize(float cx, float cy, float w, float h, float angle)
    {
        const float quarter = MathF.PI / 4, half = MathF.PI / 2;
        while (angle > quarter) { angle -= half; (w, h) = (h, w); }
        while (angle <= -quarter) { angle += half; (w, h) = (h, w); }
        // Texto de tela quase sempre e reto: zera inclinacoes minimas.
        if (Math.Abs(angle) < 0.03f) angle = 0;
        return new RotatedBox(cx, cy, w, h, angle);
    }

    private static float MeanScore(ReadOnlySpan<float> prob, int width, int height, RotatedBox r)
    {
        var b = r.Bounds.Intersect(new RectI(0, 0, width, height));
        float c = MathF.Cos(r.Angle), s = MathF.Sin(r.Angle);
        float hw = r.Width / 2, hh = r.Height / 2;
        double sum = 0; int n = 0;
        for (int y = b.Y; y < b.Bottom; y++)
        {
            for (int x = b.X; x < b.Right; x++)
            {
                float dx = x + 0.5f - r.Cx, dy = y + 0.5f - r.Cy;
                if (Math.Abs(dx * c + dy * s) > hw || Math.Abs(-dx * s + dy * c) > hh) continue;
                sum += prob[y * width + x]; n++;
            }
        }
        return n == 0 ? 0 : (float)(sum / n);
    }
}
