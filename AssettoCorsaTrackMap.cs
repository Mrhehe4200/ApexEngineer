using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace ApexEngineer;

internal sealed class AssettoCorsaTrackMap
{
    private const double Width = 600;
    private const double Height = 300;
    private const double Padding = 30;
    private readonly Point[] _screenPoints;
    private readonly (float X, float Z)[] _worldPoints;
    private readonly double _minX, _minZ, _scale, _offsetX, _offsetY;

    private AssettoCorsaTrackMap((float X, float Z)[] worldPoints)
    {
        _worldPoints = worldPoints;
        _minX = worldPoints.Min(p => p.X); _minZ = worldPoints.Min(p => p.Z);
        var spanX = Math.Max(worldPoints.Max(p => p.X) - _minX, 1);
        var spanZ = Math.Max(worldPoints.Max(p => p.Z) - _minZ, 1);
        _scale = Math.Min((Width - Padding * 2) / spanX, (Height - Padding * 2) / spanZ);
        _offsetX = (Width - spanX * _scale) / 2;
        _offsetY = (Height - spanZ * _scale) / 2;
        _screenPoints = ProjectToCanvas(worldPoints);
    }

    public static bool TryLoad(string track, string layout, out AssettoCorsaTrackMap? map, out string detail)
    {
        map = null;
        detail = "Assetto Corsa track files not found.";
        var root = FindGameRoot();
        if (root is null) return false;

        var tracksRoot = Path.Combine(root, "content", "tracks");
        if (!Directory.Exists(tracksRoot)) return false;
        var trackFolder = FindDirectory(tracksRoot, track);
        if (trackFolder is null) return false;

        var aiCandidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(layout))
        {
            var layoutFolder = FindDirectory(trackFolder, layout);
            if (layoutFolder is not null) aiCandidates.Add(Path.Combine(layoutFolder, "ai", "fast_lane.ai"));
        }
        aiCandidates.Add(Path.Combine(trackFolder, "ai", "fast_lane.ai"));
        foreach (var file in aiCandidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(file)) continue;
            try
            {
                var worldPoints = ReadAiSpline(file);
                if (worldPoints.Length < 8) continue;
                map = new AssettoCorsaTrackMap(worldPoints);
                detail = $"Loaded {worldPoints.Length:N0} points from {Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(file)))} AI line.";
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                detail = $"Could not read the track AI line: {ex.Message}";
            }
        }
        detail = string.IsNullOrWhiteSpace(layout)
            ? "This track has no fast_lane.ai racing line installed."
            : $"No fast_lane.ai found for layout '{layout}'.";
        return false;
    }

    public void Draw(Canvas canvas, float carX, float carZ, Brush accent, Brush road)
    {
        canvas.Children.Clear();
        var polyline = new PointCollection(_screenPoints);
        canvas.Children.Add(new Polyline
        {
            Points = polyline,
            Stroke = road,
            StrokeThickness = 22,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        canvas.Children.Add(new Polyline
        {
            Points = new PointCollection(_screenPoints),
            Stroke = accent,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });

        var carPoint = ProjectWorld(carX, carZ);
        var index = 0;
        var nearestDistance = double.PositiveInfinity;
        for (var i = 0; i < _screenPoints.Length; i++)
        {
            var distance = (_screenPoints[i] - carPoint).LengthSquared;
            if (distance < nearestDistance) { nearestDistance = distance; index = i; }
        }
        var next = (index + 1) % _screenPoints.Length;
        var current = _screenPoints[index];
        var ahead = _screenPoints[next];
        var angle = Math.Atan2(ahead.Y - current.Y, ahead.X - current.X) * 180 / Math.PI + 90;
        var arrow = new Polygon
        {
            Points = new PointCollection([new Point(0, -12), new Point(8, 9), new Point(0, 5), new Point(-8, 9)]),
            Fill = Brushes.White,
            Stroke = accent,
            StrokeThickness = 2,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(angle)
        };
        Canvas.SetLeft(arrow, carPoint.X - 9);
        Canvas.SetTop(arrow, carPoint.Y - 9);
        canvas.Children.Add(arrow);
    }

    private Point[] ProjectToCanvas((float X, float Z)[] points)
    {
        var result = points.Select(p => ProjectWorld(p.X, p.Z)).ToArray();
        if ((result[0] - result[^1]).Length > 1.5) result = [.. result, result[0]];
        return result;
    }

    private Point ProjectWorld(double x, double z) => new(_offsetX + (x - _minX) * _scale, _offsetY + (z - _minZ) * _scale);

    private static (float X, float Z)[] ReadAiSpline(string file)
    {
        using var stream = File.OpenRead(file);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 16) throw new InvalidDataException("File header is incomplete.");
        _ = reader.ReadInt32(); // format version
        var count = reader.ReadInt32();
        _ = reader.ReadInt32(); // nominal lap time
        _ = reader.ReadInt32(); // sample count
        if (count is < 8 or > 2_000_000 || 16L + count * 20L > stream.Length)
            throw new InvalidDataException("The fast_lane.ai point table is not valid.");

        var points = new (float X, float Z)[count];
        for (var i = 0; i < count; i++)
        {
            points[i] = (reader.ReadSingle(), 0);
            _ = reader.ReadSingle(); // vertical axis
            points[i].Z = reader.ReadSingle();
            _ = reader.ReadSingle(); // spline distance
            _ = reader.ReadInt32();
        }
        return points.Where(p => float.IsFinite(p.X) && float.IsFinite(p.Z)).ToArray();
    }

    private static string? FindGameRoot()
    {
        foreach (var processName in new[] { "acs", "AssettoCorsa" })
        {
            foreach (var process in Process.GetProcessesByName(processName))
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(path)) return Path.GetDirectoryName(path);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                finally { process.Dispose(); }
            }
        }
        return null;
    }

    private static string? FindDirectory(string parent, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var direct = Path.Combine(parent, Path.GetFileName(name));
        if (Directory.Exists(direct)) return direct;
        try
        {
            return Directory.EnumerateDirectories(parent).FirstOrDefault(p =>
                Path.GetFileName(p).Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (UnauthorizedAccessException) { return null; }
    }
}

