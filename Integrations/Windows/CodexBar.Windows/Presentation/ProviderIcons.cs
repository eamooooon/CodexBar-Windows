using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace CodexBar.Windows.Presentation;

/// Renders the Mac app's provider SVGs (Sources/CodexBar/Resources/ProviderIcon-*.svg) as monochrome template
/// images, the way AppKit draws them with `isTemplate = true`.
public static class ProviderIcons
{
    private static readonly ConcurrentDictionary<string, (Geometry Geometry, Rect ViewBox)?> Cache = new();

    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Resources", "ProviderIcons");

    public static ImageSource? Template(string iconResourceName, Color color)
    {
        var shape = Load(iconResourceName);
        if (shape == null)
        {
            return null;
        }
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(shape.Value.ViewBox)));
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        group.Children.Add(new GeometryDrawing(brush, null, shape.Value.Geometry));
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    public static (Geometry Geometry, Rect ViewBox)? Load(string iconResourceName) =>
        Cache.GetOrAdd(iconResourceName, name =>
        {
            var path = Path.Combine(Directory, name + ".svg");
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                return Parse(XDocument.Load(path));
            }
            catch (Exception error) when (error is System.Xml.XmlException or FormatException or IOException)
            {
                return null;
            }
        });

    private static (Geometry, Rect)? Parse(XDocument document)
    {
        var root = document.Root;
        if (root == null)
        {
            return null;
        }
        var viewBox = ParseViewBox(root);
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        Collect(root, Matrix.Identity, group, inheritedFillNone: false);
        if (group.Children.Count == 0)
        {
            return null;
        }
        group.Freeze();
        return (group, viewBox);
    }

    private static Rect ParseViewBox(XElement root)
    {
        var raw = (string?)root.Attribute("viewBox");
        var parts = raw?.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        if (parts is { Length: 4 })
        {
            return new Rect(parts[0], parts[1], parts[2], parts[3]);
        }
        var width = ParseLength((string?)root.Attribute("width")) ?? 100;
        var height = ParseLength((string?)root.Attribute("height")) ?? 100;
        return new Rect(0, 0, width, height);
    }

    private static readonly string[] SkippedContainers = { "defs", "clipPath", "mask", "linearGradient", "radialGradient", "title", "metadata", "style" };

    private static void Collect(XElement element, Matrix parent, GeometryGroup output, bool inheritedFillNone)
    {
        var matrix = Multiply(ParseTransform((string?)element.Attribute("transform")), parent);
        var fill = (string?)element.Attribute("fill") ?? StyleValue(element, "fill");
        var fillNone = fill == null ? inheritedFillNone : fill.Trim() == "none";
        foreach (var child in element.Elements())
        {
            var name = child.Name.LocalName;
            if (SkippedContainers.Contains(name))
            {
                continue;
            }
            if (name == "g" || name == "svg")
            {
                Collect(child, matrix, output, fillNone);
                continue;
            }
            var geometry = ShapeGeometry(child);
            if (geometry == null)
            {
                continue;
            }
            var childMatrix = Multiply(ParseTransform((string?)child.Attribute("transform")), matrix);
            var childFill = (string?)child.Attribute("fill") ?? StyleValue(child, "fill");
            var isFillNone = childFill == null ? fillNone : childFill.Trim() == "none";
            var stroke = (string?)child.Attribute("stroke") ?? StyleValue(child, "stroke");
            if (isFillNone)
            {
                if (stroke == null || stroke.Trim() == "none")
                {
                    continue;
                }
                var width = ParseLength((string?)child.Attribute("stroke-width") ?? StyleValue(child, "stroke-width")) ?? 1;
                var pen = new Pen(Brushes.Black, width)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round,
                };
                geometry = geometry.GetWidenedPathGeometry(pen);
            }
            else if (((string?)child.Attribute("fill-rule") ?? StyleValue(child, "fill-rule")) == "evenodd" &&
                     geometry is PathGeometry pathGeometry)
            {
                pathGeometry.FillRule = FillRule.EvenOdd;
            }
            if (!childMatrix.IsIdentity)
            {
                geometry = geometry.Clone();
                geometry.Transform = new MatrixTransform(childMatrix);
            }
            output.Children.Add(geometry);
        }
    }

    private static string? StyleValue(XElement element, string property)
    {
        var style = (string?)element.Attribute("style");
        if (style == null)
        {
            return null;
        }
        foreach (var declaration in style.Split(';'))
        {
            var pair = declaration.Split(':', 2);
            if (pair.Length == 2 && pair[0].Trim() == property)
            {
                return pair[1].Trim();
            }
        }
        return null;
    }

    private static Geometry? ShapeGeometry(XElement element)
    {
        double Number(string attribute, double fallback = 0) =>
            ParseLength((string?)element.Attribute(attribute)) ?? fallback;

        switch (element.Name.LocalName)
        {
            case "path":
                var data = (string?)element.Attribute("d");
                return string.IsNullOrWhiteSpace(data) ? null : ParsePathData(data);
            case "rect":
                var rx = Number("rx", Number("ry"));
                var ry = Number("ry", rx);
                return new RectangleGeometry(
                    new Rect(Number("x"), Number("y"), Number("width"), Number("height")), rx, ry);
            case "circle":
                var radius = Number("r");
                return new EllipseGeometry(new Point(Number("cx"), Number("cy")), radius, radius);
            case "ellipse":
                return new EllipseGeometry(new Point(Number("cx"), Number("cy")), Number("rx"), Number("ry"));
            case "polygon":
            case "polyline":
                var points = ((string?)element.Attribute("points") ?? "")
                    .Split(new[] { ' ', ',', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
                if (points.Length < 4)
                {
                    return null;
                }
                var figure = new PathFigure { StartPoint = new Point(points[0], points[1]), IsClosed = element.Name.LocalName == "polygon" };
                for (var i = 2; i + 1 < points.Length; i += 2)
                {
                    figure.Segments.Add(new LineSegment(new Point(points[i], points[i + 1]), true));
                }
                return new PathGeometry(new[] { figure });
            case "line":
                var line = new PathFigure { StartPoint = new Point(Number("x1"), Number("y1")) };
                line.Segments.Add(new LineSegment(new Point(Number("x2"), Number("y2")), true));
                return new PathGeometry(new[] { line });
            default:
                return null;
        }
    }

    private static readonly Regex PathToken = new(@"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

    /// SVG allows `1.5.5` and `-1-2`; WPF's path mini-language needs explicit separators.
    private static Geometry ParsePathData(string data)
    {
        var normalized = string.Join(" ", PathToken.Matches(data).Select(match => match.Value));
        var geometry = Geometry.Parse(normalized);
        return geometry is PathGeometry ? geometry : PathGeometry.CreateFromGeometry(geometry);
    }

    private static double? ParseLength(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        var trimmed = raw.Trim().TrimEnd('x', 'p').Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static Matrix Multiply(Matrix child, Matrix parent)
    {
        var result = child;
        result.Append(parent);
        return result;
    }

    private static Matrix ParseTransform(string? transform)
    {
        var matrix = Matrix.Identity;
        if (string.IsNullOrWhiteSpace(transform))
        {
            return matrix;
        }
        foreach (Match match in Regex.Matches(transform, @"(\w+)\s*\(([^)]*)\)"))
        {
            var values = match.Groups[2].Value
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
            var step = Matrix.Identity;
            switch (match.Groups[1].Value)
            {
                case "matrix" when values.Length == 6:
                    step = new Matrix(values[0], values[1], values[2], values[3], values[4], values[5]);
                    break;
                case "translate":
                    step.Translate(values.ElementAtOrDefault(0), values.ElementAtOrDefault(1));
                    break;
                case "scale":
                    var sx = values.ElementAtOrDefault(0);
                    step.Scale(sx, values.Length > 1 ? values[1] : sx);
                    break;
                case "rotate":
                    if (values.Length >= 3)
                    {
                        step.RotateAt(values[0], values[1], values[2]);
                    }
                    else if (values.Length == 1)
                    {
                        step.Rotate(values[0]);
                    }
                    break;
            }
            // SVG applies the rightmost transform first.
            step.Append(matrix);
            matrix = step;
        }
        return matrix;
    }
}
