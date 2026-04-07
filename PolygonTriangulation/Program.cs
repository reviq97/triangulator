using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MonotonePolygonTriangulation
{
    public enum VertexType
    {
        Start,
        End,
        Split,
        Merge,
        Regular
    }

    public readonly struct Point2D
    {
        public readonly double X;
        public readonly double Y;

        public Point2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        public override string ToString()
            => $"({X.ToString("0.###", CultureInfo.InvariantCulture)}, {Y.ToString("0.###", CultureInfo.InvariantCulture)})";
    }

    public readonly struct Diagonal
    {
        public readonly int A;
        public readonly int B;

        public Diagonal(int a, int b)
        {
            if (a < b) { A = a; B = b; }
            else { A = b; B = a; }
        }

        public override string ToString() => $"{A} - {B}";
    }

    public readonly struct Triangle
    {
        public readonly Point2D A;
        public readonly Point2D B;
        public readonly Point2D C;

        public Triangle(Point2D a, Point2D b, Point2D c)
        {
            A = a; B = b; C = c;
        }

        public override string ToString() => $"[{A}, {B}, {C}]";
    }

    internal sealed class Vertex
    {
        public int Index;
        public Point2D P;
        public int Prev;
        public int Next;
        public VertexType Type;

        public Vertex(int index, Point2D p)
        {
            Index = index;
            P = p;
        }
    }

    internal sealed class EdgeRef
    {
        // Krawędź skierowana od upper -> lower
        public int Upper;
        public int Lower;

        public EdgeRef(int upper, int lower)
        {
            Upper = upper;
            Lower = lower;
        }

        public override string ToString() => $"E({Upper}->{Lower})";
    }

    internal sealed class SweepStatus
    {
        private readonly List<EdgeRef> _edges = new();
        private readonly List<Point2D> _pts;
        private readonly Dictionary<(int, int), int> _helper = new();

        public double SweepY { get; set; }

        public SweepStatus(List<Point2D> pts)
        {
            _pts = pts;
        }

        private static (int, int) Key(EdgeRef e) => (e.Upper, e.Lower);

        public void Insert(EdgeRef e, int helperVertex)
        {
            _edges.Add(e);
            _helper[Key(e)] = helperVertex;
            Sort();
        }

        public void Remove(EdgeRef e)
        {
            _edges.RemoveAll(x => x.Upper == e.Upper && x.Lower == e.Lower);
            _helper.Remove(Key(e));
        }

        public bool Contains(EdgeRef e)
        {
            return _edges.Any(x => x.Upper == e.Upper && x.Lower == e.Lower);
        }

        public int GetHelper(EdgeRef e) => _helper[Key(e)];

        public void SetHelper(EdgeRef e, int vertexIndex) => _helper[Key(e)] = vertexIndex;

        public EdgeRef? FindEdgeDirectlyLeftOf(Point2D p)
        {
            Sort();

            EdgeRef? best = null;
            double bestX = double.NegativeInfinity;

            foreach (var e in _edges)
            {
                double x = XAtY(e, SweepY);
                if (x < p.X && x > bestX)
                {
                    bestX = x;
                    best = e;
                }
            }

            return best;
        }

        private void Sort()
        {
            _edges.Sort((a, b) =>
            {
                double xa = XAtY(a, SweepY);
                double xb = XAtY(b, SweepY);
                int cmp = xa.CompareTo(xb);
                if (cmp != 0) return cmp;

                // deterministycznie
                cmp = a.Upper.CompareTo(b.Upper);
                if (cmp != 0) return cmp;
                return a.Lower.CompareTo(b.Lower);
            });
        }

        private double XAtY(EdgeRef e, double y)
        {
            var p = _pts[e.Upper];
            var q = _pts[e.Lower];

            if (Math.Abs(p.Y - q.Y) < 1e-12)
                return Math.Min(p.X, q.X);

            double t = (y - p.Y) / (q.Y - p.Y);
            return p.X + t * (q.X - p.X);
        }
    }

    public sealed class TriangulationResult
    {
        public List<Diagonal> MonotoneDiagonals { get; } = new();
        public List<List<int>> MonotonePolygons { get; } = new();
        public List<Triangle> Triangles { get; } = new();
    }

    public static class Geometry
    {
        public const double Eps = 1e-9;

        public static double Cross(Point2D a, Point2D b, Point2D c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        public static double PolygonArea(IReadOnlyList<Point2D> poly)
        {
            double s = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                s += a.X * b.Y - a.Y * b.X;
            }
            return 0.5 * s;
        }

        public static bool IsCCW(IReadOnlyList<Point2D> poly) => PolygonArea(poly) > 0;

        public static bool IsAbove(Point2D p, Point2D q)
        {
            return p.Y > q.Y + Eps || (Math.Abs(p.Y - q.Y) <= Eps && p.X < q.X - Eps);
        }

        public static bool IsBelow(Point2D p, Point2D q)
        {
            return p.Y < q.Y - Eps || (Math.Abs(p.Y - q.Y) <= Eps && p.X > q.X + Eps);
        }

        public static bool Equals(Point2D a, Point2D b)
        {
            return Math.Abs(a.X - b.X) <= Eps && Math.Abs(a.Y - b.Y) <= Eps;
        }

        public static bool OnSegment(Point2D a, Point2D b, Point2D p)
        {
            if (Math.Abs(Cross(a, b, p)) > Eps) return false;

            return p.X <= Math.Max(a.X, b.X) + Eps &&
                   p.X >= Math.Min(a.X, b.X) - Eps &&
                   p.Y <= Math.Max(a.Y, b.Y) + Eps &&
                   p.Y >= Math.Min(a.Y, b.Y) - Eps;
        }

        public static bool SegmentsIntersect(Point2D a, Point2D b, Point2D c, Point2D d)
        {
            double c1 = Cross(a, b, c);
            double c2 = Cross(a, b, d);
            double c3 = Cross(c, d, a);
            double c4 = Cross(c, d, b);

            if (((c1 > Eps && c2 < -Eps) || (c1 < -Eps && c2 > Eps)) &&
                ((c3 > Eps && c4 < -Eps) || (c3 < -Eps && c4 > Eps)))
                return true;

            if (Math.Abs(c1) <= Eps && OnSegment(a, b, c)) return true;
            if (Math.Abs(c2) <= Eps && OnSegment(a, b, d)) return true;
            if (Math.Abs(c3) <= Eps && OnSegment(c, d, a)) return true;
            if (Math.Abs(c4) <= Eps && OnSegment(c, d, b)) return true;

            return false;
        }

        public static bool PointInTriangleStrict(Point2D a, Point2D b, Point2D c, Point2D p)
        {
            double c1 = Cross(a, b, p);
            double c2 = Cross(b, c, p);
            double c3 = Cross(c, a, p);

            bool pos = c1 > Eps && c2 > Eps && c3 > Eps;
            bool neg = c1 < -Eps && c2 < -Eps && c3 < -Eps;
            return pos || neg;
        }
    }

    public sealed class PolygonTriangulator
    {
        private readonly List<Point2D> _points;
        private readonly List<Vertex> _vertices;

        public PolygonTriangulator(IEnumerable<Point2D> polygon)
        {
            _points = polygon.ToList();
            if (_points.Count < 3)
                throw new ArgumentException("Wielokąt musi mieć co najmniej 3 wierzchołki.");

            if (!Geometry.IsCCW(_points))
                _points.Reverse();

            _vertices = BuildVertices(_points);
            ClassifyVertices();
        }

        public TriangulationResult Triangulate()
        {
            var result = new TriangulationResult();

            var diagonals = MakeMonotone();
            result.MonotoneDiagonals.AddRange(diagonals);

            var pieces = SplitPolygonByDiagonals(diagonals);
            result.MonotonePolygons.AddRange(pieces);

            foreach (var piece in pieces)
            {
                var tris = TriangulateMonotonePolygon(piece);
                result.Triangles.AddRange(tris);
            }

            return result;
        }

        public IReadOnlyList<VertexType> GetVertexTypes()
        {
            return _vertices.OrderBy(v => v.Index).Select(v => v.Type).ToList();
        }

        private static List<Vertex> BuildVertices(List<Point2D> pts)
        {
            int n = pts.Count;
            var verts = new List<Vertex>(n);

            for (int i = 0; i < n; i++)
                verts.Add(new Vertex(i, pts[i]));

            for (int i = 0; i < n; i++)
            {
                verts[i].Prev = (i - 1 + n) % n;
                verts[i].Next = (i + 1) % n;
            }

            return verts;
        }

        private void ClassifyVertices()
        {
            foreach (var v in _vertices)
            {
                var prev = _vertices[v.Prev].P;
                var next = _vertices[v.Next].P;
                var curr = v.P;

                bool prevBelow = Geometry.IsBelow(prev, curr);
                bool nextBelow = Geometry.IsBelow(next, curr);
                bool prevAbove = Geometry.IsAbove(prev, curr);
                bool nextAbove = Geometry.IsAbove(next, curr);

                double orient = Geometry.Cross(prev, curr, next);

                if (prevBelow && nextBelow)
                {
                    v.Type = orient > 0 ? VertexType.Start : VertexType.Split;
                }
                else if (prevAbove && nextAbove)
                {
                    v.Type = orient > 0 ? VertexType.End : VertexType.Merge;
                }
                else
                {
                    v.Type = VertexType.Regular;
                }
            }
        }

        private List<Diagonal> MakeMonotone()
        {
            var diagonals = new List<Diagonal>();
            var status = new SweepStatus(_points);

            var queue = _vertices
                .OrderByDescending(v => v.P.Y)
                .ThenBy(v => v.P.X)
                .ToList();

            foreach (var v in queue)
            {
                status.SweepY = v.P.Y - 1e-7;

                switch (v.Type)
                {
                    case VertexType.Start:
                        HandleStartVertex(v, status);
                        break;

                    case VertexType.End:
                        HandleEndVertex(v, status, diagonals);
                        break;

                    case VertexType.Split:
                        HandleSplitVertex(v, status, diagonals);
                        break;

                    case VertexType.Merge:
                        HandleMergeVertex(v, status, diagonals);
                        break;

                    case VertexType.Regular:
                        HandleRegularVertex(v, status, diagonals);
                        break;
                }
            }

            return diagonals.DistinctBy(d => (d.A, d.B)).ToList();
        }

        private void HandleStartVertex(Vertex v, SweepStatus status)
        {
            var e = DownwardEdgeFrom(v.Index, v.Next);
            if (e != null)
                status.Insert(e, v.Index);
        }

        private void HandleEndVertex(Vertex v, SweepStatus status, List<Diagonal> diagonals)
        {
            var ePrev = DownwardEdgeFrom(v.Prev, v.Index);
            if (ePrev != null && status.Contains(ePrev))
            {
                int h = status.GetHelper(ePrev);
                if (_vertices[h].Type == VertexType.Merge)
                    AddDiagonalSafe(diagonals, v.Index, h);

                status.Remove(ePrev);
            }
        }

        private void HandleSplitVertex(Vertex v, SweepStatus status, List<Diagonal> diagonals)
        {
            var leftEdge = status.FindEdgeDirectlyLeftOf(v.P);
            if (leftEdge == null)
                throw new InvalidOperationException("Nie znaleziono krawędzi na lewo od wierzchołka dzielącego.");

            int helper = status.GetHelper(leftEdge);
            AddDiagonalSafe(diagonals, v.Index, helper);
            status.SetHelper(leftEdge, v.Index);

            var e = DownwardEdgeFrom(v.Index, v.Next);
            if (e != null)
                status.Insert(e, v.Index);
        }

        private void HandleMergeVertex(Vertex v, SweepStatus status, List<Diagonal> diagonals)
        {
            var ePrev = DownwardEdgeFrom(v.Prev, v.Index);
            if (ePrev != null && status.Contains(ePrev))
            {
                int helper = status.GetHelper(ePrev);
                if (_vertices[helper].Type == VertexType.Merge)
                    AddDiagonalSafe(diagonals, v.Index, helper);

                status.Remove(ePrev);
            }

            var leftEdge = status.FindEdgeDirectlyLeftOf(v.P);
            if (leftEdge != null)
            {
                int helper = status.GetHelper(leftEdge);
                if (_vertices[helper].Type == VertexType.Merge)
                    AddDiagonalSafe(diagonals, v.Index, helper);

                status.SetHelper(leftEdge, v.Index);
            }
        }

        private void HandleRegularVertex(Vertex v, SweepStatus status, List<Diagonal> diagonals)
        {
            // wnętrze po prawej -> jesteśmy na lewym łańcuchu, schodzimy w dół po e_prev
            if (InteriorOnRight(v.Index))
            {
                var ePrev = DownwardEdgeFrom(v.Prev, v.Index);
                if (ePrev != null && status.Contains(ePrev))
                {
                    int helper = status.GetHelper(ePrev);
                    if (_vertices[helper].Type == VertexType.Merge)
                        AddDiagonalSafe(diagonals, v.Index, helper);

                    status.Remove(ePrev);
                }

                var e = DownwardEdgeFrom(v.Index, v.Next);
                if (e != null)
                    status.Insert(e, v.Index);
            }
            else
            {
                var leftEdge = status.FindEdgeDirectlyLeftOf(v.P);
                if (leftEdge != null)
                {
                    int helper = status.GetHelper(leftEdge);
                    if (_vertices[helper].Type == VertexType.Merge)
                        AddDiagonalSafe(diagonals, v.Index, helper);

                    status.SetHelper(leftEdge, v.Index);
                }
            }
        }

        private bool InteriorOnRight(int i)
        {
            // dla CCW: regular vertex ma wnętrze po prawej, gdy next jest poniżej
            var v = _vertices[i];
            return Geometry.IsBelow(_vertices[v.Next].P, v.P);
        }

        private EdgeRef? DownwardEdgeFrom(int a, int b)
        {
            var pa = _points[a];
            var pb = _points[b];

            if (Geometry.IsAbove(pa, pb))
                return new EdgeRef(a, b);

            return null;
        }

        private void AddDiagonalSafe(List<Diagonal> diagonals, int a, int b)
        {
            if (a == b) return;
            if (IsPolygonEdge(a, b)) return;

            var d = new Diagonal(a, b);
            if (!diagonals.Any(x => x.A == d.A && x.B == d.B))
                diagonals.Add(d);
        }

        private bool IsPolygonEdge(int a, int b)
        {
            int n = _points.Count;
            return (a + 1) % n == b || (b + 1) % n == a;
        }

        private List<List<int>> SplitPolygonByDiagonals(List<Diagonal> diagonals)
        {
            var pieces = new List<List<int>>
    {
        Enumerable.Range(0, _points.Count).ToList()
    };

            foreach (var d in diagonals)
            {
                bool splitDone = false;

                for (int i = 0; i < pieces.Count; i++)
                {
                    var poly = pieces[i];
                    int ia = poly.IndexOf(d.A);
                    int ib = poly.IndexOf(d.B);

                    if (ia == -1 || ib == -1)
                        continue;

                    var (p1, p2) = SplitSinglePolygonByDiagonal(poly, ia, ib);

                    pieces.RemoveAt(i);
                    pieces.Add(p1);
                    pieces.Add(p2);

                    splitDone = true;
                    break;
                }

                if (!splitDone)
                    throw new InvalidOperationException($"Nie udało się rozciąć żadnej części przekątną {d.A}-{d.B}");
            }

            return pieces;
        }

        private (List<int>, List<int>) SplitSinglePolygonByDiagonal(List<int> poly, int ia, int ib)
        {
            if (ia == ib)
                throw new ArgumentException("Przekątna nie może łączyć tego samego wierzchołka.");

            if (ia > ib)
                (ia, ib) = (ib, ia);

            var part1 = new List<int>();
            for (int i = ia; i <= ib; i++)
                part1.Add(poly[i]);

            var part2 = new List<int>();
            for (int i = ib; i < poly.Count; i++)
                part2.Add(poly[i]);
            for (int i = 0; i <= ia; i++)
                part2.Add(poly[i]);

            return (part1, part2);
        }

        private double PolygonAreaIndices(List<int> poly)
        {
            double s = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = _points[poly[i]];
                var b = _points[poly[(i + 1) % poly.Count]];
                s += a.X * b.Y - a.Y * b.X;
            }
            return 0.5 * s;
        }

        private List<Triangle> TriangulateMonotonePolygon(List<int> poly)
        {
            if (poly.Count == 3)
            {
                return new List<Triangle>
        {
            new Triangle(_points[poly[0]], _points[poly[1]], _points[poly[2]])
        };
            }

            // Zamiast stackowego triangulowania:
            return TriangulateMonotoneWithStack(poly);
            //return EarClip(poly);
        }

        private bool IsYMonotone(List<int> poly)
        {
            int n = poly.Count;
            int top = 0, bottom = 0;

            for (int i = 1; i < n; i++)
            {
                if (Geometry.IsAbove(_points[poly[i]], _points[poly[top]]))
                    top = i;
                if (Geometry.IsBelow(_points[poly[i]], _points[poly[bottom]]))
                    bottom = i;
            }

            int i1 = top;
            bool ok1 = true;
            while (i1 != bottom)
            {
                int ni = (i1 + 1) % n;
                if (Geometry.IsAbove(_points[poly[ni]], _points[poly[i1]]))
                {
                    ok1 = false;
                    break;
                }
                i1 = ni;
            }

            int i2 = top;
            bool ok2 = true;
            while (i2 != bottom)
            {
                int pi = (i2 - 1 + n) % n;
                if (Geometry.IsAbove(_points[poly[pi]], _points[poly[i2]]))
                {
                    ok2 = false;
                    break;
                }
                i2 = pi;
            }

            return ok1 && ok2;
        }

        private List<Triangle> TriangulateMonotoneWithStack(List<int> poly)
        {
            int n = poly.Count;
            int top = 0, bottom = 0;

            for (int i = 1; i < n; i++)
            {
                if (Geometry.IsAbove(_points[poly[i]], _points[poly[top]]))
                    top = i;
                if (Geometry.IsBelow(_points[poly[i]], _points[poly[bottom]]))
                    bottom = i;
            }

            var leftChain = new HashSet<int>();
            int k = top;
            leftChain.Add(poly[k]);
            while (k != bottom)
            {
                k = (k + 1) % n;
                leftChain.Add(poly[k]);
            }

            var ordered = poly
                .OrderByDescending(idx => _points[idx].Y)
                .ThenBy(idx => _points[idx].X)
                .ToList();

            var stack = new Stack<int>();
            stack.Push(ordered[0]);
            stack.Push(ordered[1]);

            var triangles = new List<Triangle>();

            for (int j = 2; j < ordered.Count - 1; j++)
            {
                int uj = ordered[j];
                int topStack = stack.Peek();

                bool differentChains = leftChain.Contains(uj) != leftChain.Contains(topStack);

                if (differentChains)
                {
                    int last = stack.Pop();
                    while (stack.Count > 0)
                    {
                        int s = stack.Pop();
                        triangles.Add(new Triangle(_points[uj], _points[last], _points[s]));
                        last = s;
                    }

                    stack.Push(ordered[j - 1]);
                    stack.Push(uj);
                }
                else
                {
                    int last = stack.Pop();
                    while (stack.Count > 0)
                    {
                        int s = stack.Peek();
                        if (DiagonalInsideMonotone(uj, last, s, leftChain.Contains(uj)))
                        {
                            stack.Pop();
                            triangles.Add(new Triangle(_points[uj], _points[last], _points[s]));
                            last = s;
                        }
                        else
                            break;
                    }

                    stack.Push(last);
                    stack.Push(uj);
                }
            }

            int un = ordered[^1];
            stack.Pop();
            while (stack.Count > 1)
            {
                int a = stack.Pop();
                int b = stack.Peek();
                triangles.Add(new Triangle(_points[un], _points[a], _points[b]));
            }

            return triangles;
        }

        private bool DiagonalInsideMonotone(int u, int a, int b, bool onLeftChain)
        {
            double c = Geometry.Cross(_points[u], _points[a], _points[b]);

            // UWAGA: odwrócone względem Twojej wersji
            return onLeftChain ? c < 0 : c > 0;
        }

        private List<Triangle> EarClip(List<int> poly)
        {
            var result = new List<Triangle>();
            var work = new List<int>(poly);

            if (PolygonAreaIndices(work) < 0)
                work.Reverse();

            while (work.Count > 3)
            {
                bool clipped = false;

                for (int i = 0; i < work.Count; i++)
                {
                    int prev = work[(i - 1 + work.Count) % work.Count];
                    int curr = work[i];
                    int next = work[(i + 1) % work.Count];

                    if (Geometry.Cross(_points[prev], _points[curr], _points[next]) <= Geometry.Eps)
                        continue;

                    bool contains = false;
                    for (int j = 0; j < work.Count; j++)
                    {
                        int p = work[j];
                        if (p == prev || p == curr || p == next) continue;

                        if (Geometry.PointInTriangleStrict(_points[prev], _points[curr], _points[next], _points[p]))
                        {
                            contains = true;
                            break;
                        }
                    }

                    if (!contains)
                    {
                        result.Add(new Triangle(_points[prev], _points[curr], _points[next]));
                        work.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                }

                if (!clipped)
                    throw new InvalidOperationException("Nie udało się dokończyć ear clipping. Dane mogą nie tworzyć poprawnego wielokąta prostego.");
            }

            result.Add(new Triangle(_points[work[0]], _points[work[1]], _points[work[2]]));
            return result;
        }
    }

    public static class Program
    {
        public static void Main()
        {
            // Przykładowy wielokąt prosty (CCW lub CW - program i tak poprawi orientację)
            var polygon = new List<Point2D>
            {
                new Point2D(3, 0),
                new Point2D(6, 2),
                new Point2D(8, -2),
                new Point2D(7, 5),
                new Point2D(11, 4),
                new Point2D(14, 10),
                new Point2D(13, 9),
                new Point2D(11, 15),
                new Point2D(9, 13),
                new Point2D(7, 15),
                new Point2D(5, 12),
                new Point2D(6, 10),
                new Point2D(5, 7),
                new Point2D(4, 9),
                new Point2D(1, 4),
            };

            var triangulator = new PolygonTriangulator(polygon);
            var result = triangulator.Triangulate();
            var types = triangulator.GetVertexTypes();

            Console.WriteLine("=== Wierzchołki ===");
            for (int i = 0; i < polygon.Count; i++)
            {
                Console.WriteLine($"{i}: {polygon[i]}  typ = {types[i]}");
            }

            Console.WriteLine();
            Console.WriteLine("=== Przekątne dzielące na części monotoniczne ===");
            foreach (var d in result.MonotoneDiagonals)
                Console.WriteLine($"{d} : {polygon[d.A]} -> {polygon[d.B]}");

            Console.WriteLine();
            Console.WriteLine("=== Części monotoniczne (indeksy wierzchołków) ===");
            for (int i = 0; i < result.MonotonePolygons.Count; i++)
            {
                Console.WriteLine($"Część {i + 1}: {string.Join(", ", result.MonotonePolygons[i])}");
            }

            Console.WriteLine();
            Console.WriteLine("=== Trójkąty triangulacji ===");
            int t = 1;
            foreach (var tri in result.Triangles)
            {
                Console.WriteLine($"T{t++}: {tri}");
            }

            SvgExporter.Export(
                filePath: "triangulacja.svg",
                polygon: polygon,
                monotoneDiagonals: result.MonotoneDiagonals,
                triangles: result.Triangles,
                vertexTypes: types
            );

            Console.WriteLine("Zapisano plik triangulacja.svg");
        }
    }

    internal static class LinqCompat
    {
        public static IEnumerable<TSource> DistinctBy<TSource, TKey>(
            this IEnumerable<TSource> source,
            Func<TSource, TKey> keySelector)
        {
            var seen = new HashSet<TKey>();
            foreach (var item in source)
            {
                if (seen.Add(keySelector(item)))
                    yield return item;
            }
        }
    }

    public static class SvgExporter
    {
        public static void Export(
            string filePath,
            IReadOnlyList<Point2D> polygon,
            IReadOnlyList<Diagonal> monotoneDiagonals,
            IReadOnlyList<Triangle> triangles,
            IReadOnlyList<VertexType>? vertexTypes = null,
            int width = 1200,
            int height = 900,
            int margin = 60)
        {
            if (polygon == null || polygon.Count < 3)
                throw new ArgumentException("Wielokąt musi mieć co najmniej 3 wierzchołki.");

            double minX = polygon.Min(p => p.X);
            double maxX = polygon.Max(p => p.X);
            double minY = polygon.Min(p => p.Y);
            double maxY = polygon.Max(p => p.Y);

            foreach (var t in triangles)
            {
                minX = Math.Min(minX, Math.Min(t.A.X, Math.Min(t.B.X, t.C.X)));
                maxX = Math.Max(maxX, Math.Max(t.A.X, Math.Max(t.B.X, t.C.X)));
                minY = Math.Min(minY, Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)));
                maxY = Math.Max(maxY, Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)));
            }

            // mały zapas na osie i opisy
            minX -= 1.0;
            maxX += 1.0;
            minY -= 1.0;
            maxY += 1.0;

            double spanX = Math.Max(1e-9, maxX - minX);
            double spanY = Math.Max(1e-9, maxY - minY);

            double scaleX = (width - 2.0 * margin) / spanX;
            double scaleY = (height - 2.0 * margin) / spanY;
            double scale = Math.Min(scaleX, scaleY);

            (double x, double y) Map(Point2D p)
            {
                double sx = margin + (p.X - minX) * scale;
                double sy = height - margin - (p.Y - minY) * scale;
                return (sx, sy);
            }

            string F(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);

            var sb = new StringBuilder();

            sb.AppendLine(@"<?xml version=""1.0"" encoding=""UTF-8""?>");
            sb.AppendLine($@"<svg xmlns=""http://www.w3.org/2000/svg"" width=""{width}"" height=""{height}"" viewBox=""0 0 {width} {height}"">");
            sb.AppendLine(@"  <rect width=""100%"" height=""100%"" fill=""white"" />");
            sb.AppendLine(@"  <g font-family=""Arial, Helvetica, sans-serif"">");

            sb.AppendLine($@"    <text x=""20"" y=""35"" font-size=""20"" fill=""black"">Triangulacja wielokąta</text>");

            DrawGridAndAxes(sb, minX, maxX, minY, maxY, Map, F, width, height, margin);

            int triIndex = 1;
            foreach (var tri in triangles)
            {
                var a = Map(tri.A);
                var b = Map(tri.B);
                var c = Map(tri.C);

                sb.AppendLine(
                    $@"    <polygon points=""{F(a.x)},{F(a.y)} {F(b.x)},{F(b.y)} {F(c.x)},{F(c.y)}"" " +
                    $@"fill=""#dbeafe"" fill-opacity=""0.35"" stroke=""#60a5fa"" stroke-width=""1.2"" />");

                double cx = (a.x + b.x + c.x) / 3.0;
                double cy = (a.y + b.y + c.y) / 3.0;
                sb.AppendLine($@"    <text x=""{F(cx)}"" y=""{F(cy)}"" font-size=""12"" fill=""#1d4ed8"">T{triIndex}</text>");
                triIndex++;
            }

            foreach (var d in monotoneDiagonals)
            {
                var p1 = Map(polygon[d.A]);
                var p2 = Map(polygon[d.B]);

                sb.AppendLine(
                    $@"    <line x1=""{F(p1.x)}"" y1=""{F(p1.y)}"" x2=""{F(p2.x)}"" y2=""{F(p2.y)}"" " +
                    $@"stroke=""#dc2626"" stroke-width=""2"" stroke-dasharray=""8,5"" />");
            }

            var polyPoints = polygon.Select(p =>
            {
                var q = Map(p);
                return $"{F(q.x)},{F(q.y)}";
            });

            sb.AppendLine(
                $@"    <polygon points=""{string.Join(" ", polyPoints)}"" fill=""none"" stroke=""black"" stroke-width=""3"" />");

            for (int i = 0; i < polygon.Count; i++)
            {
                var p = Map(polygon[i]);

                sb.AppendLine($@"    <circle cx=""{F(p.x)}"" cy=""{F(p.y)}"" r=""4.5"" fill=""black"" />");

                string label = vertexTypes != null && i < vertexTypes.Count
                    ? $"v{i} [{ShortType(vertexTypes[i])}]"
                    : $"v{i}";

                sb.AppendLine(
                    $@"    <text x=""{F(p.x + 8)}"" y=""{F(p.y - 8)}"" font-size=""14"" fill=""black"">{label}</text>");
            }

            DrawLegend(sb, width);

            if (vertexTypes != null)
                DrawVertexTypesList(sb, vertexTypes, width);

            sb.AppendLine(@"  </g>");
            sb.AppendLine(@"</svg>");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private static void DrawGridAndAxes(
            StringBuilder sb,
            double minX,
            double maxX,
            double minY,
            double maxY,
            Func<Point2D, (double x, double y)> map,
            Func<double, string> F,
            int width,
            int height,
            int margin)
        {
            int startX = (int)Math.Floor(minX);
            int endX = (int)Math.Ceiling(maxX);
            int startY = (int)Math.Floor(minY);
            int endY = (int)Math.Ceiling(maxY);

            // siatka pionowa
            for (int x = startX; x <= endX; x++)
            {
                var p1 = map(new Point2D(x, minY));
                var p2 = map(new Point2D(x, maxY));

                sb.AppendLine(
                    $@"    <line x1=""{F(p1.x)}"" y1=""{F(p1.y)}"" x2=""{F(p2.x)}"" y2=""{F(p2.y)}"" " +
                    $@"stroke=""#e5e7eb"" stroke-width=""1"" />");

                var labelPos = map(new Point2D(x, 0));
                sb.AppendLine(
                    $@"    <text x=""{F(labelPos.x + 2)}"" y=""{F(height - margin + 20)}"" font-size=""11"" fill=""#666"">{x}</text>");
            }

            // siatka pozioma
            for (int y = startY; y <= endY; y++)
            {
                var p1 = map(new Point2D(minX, y));
                var p2 = map(new Point2D(maxX, y));

                sb.AppendLine(
                    $@"    <line x1=""{F(p1.x)}"" y1=""{F(p1.y)}"" x2=""{F(p2.x)}"" y2=""{F(p2.y)}"" " +
                    $@"stroke=""#e5e7eb"" stroke-width=""1"" />");

                var labelPos = map(new Point2D(0, y));
                sb.AppendLine(
                    $@"    <text x=""{F(margin - 28)}"" y=""{F(labelPos.y - 2)}"" font-size=""11"" fill=""#666"">{y}</text>");
            }

            // oś X jeśli wpada w zakres
            if (minY <= 0 && maxY >= 0)
            {
                var a = map(new Point2D(minX, 0));
                var b = map(new Point2D(maxX, 0));
                sb.AppendLine(
                    $@"    <line x1=""{F(a.x)}"" y1=""{F(a.y)}"" x2=""{F(b.x)}"" y2=""{F(b.y)}"" " +
                    $@"stroke=""#888"" stroke-width=""2"" />");
                sb.AppendLine($@"    <text x=""{F(b.x - 15)}"" y=""{F(b.y - 8)}"" font-size=""14"" fill=""#555"">X</text>");
            }

            // oś Y jeśli wpada w zakres
            if (minX <= 0 && maxX >= 0)
            {
                var a = map(new Point2D(0, minY));
                var b = map(new Point2D(0, maxY));
                sb.AppendLine(
                    $@"    <line x1=""{F(a.x)}"" y1=""{F(a.y)}"" x2=""{F(b.x)}"" y2=""{F(b.y)}"" " +
                    $@"stroke=""#888"" stroke-width=""2"" />");
                sb.AppendLine($@"    <text x=""{F(b.x + 8)}"" y=""{F(b.y + 15)}"" font-size=""14"" fill=""#555"">Y</text>");
            }
        }

        private static void DrawLegend(StringBuilder sb, int width)
        {
            int lx = width - 320;
            int ly = 40;

            sb.AppendLine($@"    <rect x=""{lx}"" y=""{ly}"" width=""260"" height=""150"" fill=""white"" stroke=""#999"" />");
            sb.AppendLine($@"    <text x=""{lx + 12}"" y=""{ly + 24}"" font-size=""16"" fill=""black"">Legenda</text>");

            sb.AppendLine(
                $@"    <line x1=""{lx + 12}"" y1=""{ly + 44}"" x2=""{lx + 56}"" y2=""{ly + 44}"" stroke=""black"" stroke-width=""3"" />");
            sb.AppendLine($@"    <text x=""{lx + 68}"" y=""{ly + 49}"" font-size=""13"" fill=""black"">obrys wielokąta</text>");

            sb.AppendLine(
                $@"    <line x1=""{lx + 12}"" y1=""{ly + 74}"" x2=""{lx + 56}"" y2=""{ly + 74}"" stroke=""#dc2626"" stroke-width=""2"" stroke-dasharray=""8,5"" />");
            sb.AppendLine($@"    <text x=""{lx + 68}"" y=""{ly + 79}"" font-size=""13"" fill=""black"">przekątne monotoniczne</text>");

            sb.AppendLine(
                $@"    <rect x=""{lx + 12}"" y=""{ly + 92}"" width=""40"" height=""16"" fill=""#dbeafe"" fill-opacity=""0.35"" stroke=""#60a5fa"" />");
            sb.AppendLine($@"    <text x=""{lx + 68}"" y=""{ly + 105}"" font-size=""13"" fill=""black"">trójkąty triangulacji</text>");

            sb.AppendLine($@"    <text x=""{lx + 12}"" y=""{ly + 132}"" font-size=""13"" fill=""black"">opis wierzchołka: v3 [Split]</text>");
        }

        public static string ShortType(VertexType t) => t switch
        {
            VertexType.Start => "S",
            VertexType.End => "E",
            VertexType.Split => "Sp",
            VertexType.Merge => "M",
            VertexType.Regular => "R",
            _ => "?"
        };

        private static void DrawVertexTypesList(
    StringBuilder sb,
    IReadOnlyList<VertexType> vertexTypes,
    int width)
        {
            int lx = width - 320;
            int ly = 210; // pod legendą

            sb.AppendLine($@"    <text x=""{lx + 12}"" y=""{ly}"" font-size=""15"" fill=""black"">Typy wierzchołków</text>");

            int lineHeight = 16;

            for (int i = 0; i < vertexTypes.Count; i++)
            {
                sb.AppendLine(
                    $@"    <text x=""{lx + 12}"" y=""{ly + 20 + i * lineHeight}"" font-size=""13"" fill=""black"">" +
                    $"v{i} – {vertexTypes[i]}</text>");
            }
        }
    }
}