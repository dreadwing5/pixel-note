using System.Globalization;
using System.Text;
using System.Xml;

namespace PixelNote.Notes;

/// <summary>Ink as InkML, an open format of the W3C. Places are whole hundredths of a point, so nothing is lost by saving twice.</summary>
public static class InkMl
{
    const string Space = "http://www.w3.org/2003/InkML";
    const double Fine = 100,
        MostPress = 4095;

    public static void Write(Stream to, IEnumerable<Stroke> strokes)
    {
        using var xml = XmlWriter.Create(
            to,
            new()
            {
                Indent = true,
                IndentChars = " ",
                Encoding = new UTF8Encoding(false),
            }
        );
        xml.WriteStartElement("ink", Space);
        var brushes = new Dictionary<(PenKind, uint, double), string>();
        xml.WriteStartElement("definitions", Space);
        xml.WriteStartElement("traceFormat", Space);
        foreach (var (name, most) in new[] { ("X", 0), ("Y", 0), ("F", (int)MostPress), ("T", 0) })
        {
            xml.WriteStartElement("channel", Space);
            xml.WriteAttributeString("name", name);
            xml.WriteAttributeString("type", "integer");
            if (most > 0)
                xml.WriteAttributeString("max", $"{most}");
            xml.WriteAttributeString(
                "units",
                name == "T" ? "ms"
                    : name == "F" ? "dev"
                    : "0.01pt"
            );
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        var all = strokes as IReadOnlyCollection<Stroke> ?? [.. strokes];
        foreach (var stroke in all)
        {
            var brush = (stroke.Kind, stroke.Colour, stroke.Width);
            if (brushes.ContainsKey(brush))
                continue;
            var id = brushes[brush] = $"b{brushes.Count + 1}";
            xml.WriteStartElement("brush", Space);
            xml.WriteAttributeString("xml", "id", null, id);
            foreach (
                var (name, value) in new[]
                {
                    ("tip", stroke.Kind.ToString().ToLowerInvariant()),
                    ("color", $"#{stroke.Colour:x6}"),
                    ("width", stroke.Width.ToString(CultureInfo.InvariantCulture)),
                }
            )
            {
                xml.WriteStartElement("brushProperty", Space);
                xml.WriteAttributeString("name", name);
                xml.WriteAttributeString("value", value);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        var line = new StringBuilder();
        foreach (var stroke in all)
        {
            line.Clear();
            foreach (var dot in stroke.Dots)
                line.Append(line.Length > 0 ? ", " : "")
                    .Append((long)Math.Round(dot.X * Fine))
                    .Append(' ')
                    .Append((long)Math.Round(dot.Y * Fine))
                    .Append(' ')
                    .Append((int)Math.Round(Math.Clamp(dot.Press, 0, 1) * MostPress))
                    .Append(' ')
                    .Append(dot.Ms);
            xml.WriteStartElement("trace", Space);
            xml.WriteAttributeString("brushRef", "#" + brushes[(stroke.Kind, stroke.Colour, stroke.Width)]);
            xml.WriteString(line.ToString());
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }

    public static Stroke[] Read(Stream from)
    {
        using var xml = XmlReader.Create(from, new() { IgnoreWhitespace = true, IgnoreComments = true });
        var strokes = new List<Stroke>();
        var brushes = new Dictionary<string, (PenKind Kind, uint Colour, double Width)>();
        var brush = "";
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element)
                continue;
            switch (xml.LocalName)
            {
                case "brush":
                    brush = xml.GetAttribute("xml:id") ?? "";
                    brushes[brush] = (PenKind.Ball, Look.UsualColour, 2);
                    break;
                case "brushProperty":
                    var value = xml.GetAttribute("value") ?? "";
                    var known = brushes[brush];
                    brushes[brush] = xml.GetAttribute("name") switch
                    {
                        "tip" => known with { Kind = Enum.Parse<PenKind>(value, ignoreCase: true) },
                        "color" => known with { Colour = Convert.ToUInt32(value[1..], 16) },
                        "width" => known with { Width = double.Parse(value, CultureInfo.InvariantCulture) },
                        _ => known,
                    };
                    break;
                case "trace":
                    var (kind, colour, width) = brushes[(xml.GetAttribute("brushRef") ?? "#").TrimStart('#')];
                    xml.Read();
                    strokes.Add(new(kind, colour, width, Dots(xml.Value)));
                    break;
            }
        }
        return [.. strokes];
    }

    static Dot[] Dots(string text)
    {
        var dots = new Dot[text.AsSpan().Count(',') + 1];
        var n = 0;
        Span<Range> parts = stackalloc Range[5];
        foreach (var part in text.AsSpan().Split(','))
        {
            var one = text.AsSpan(part);
            if (one.Split(parts, ' ', StringSplitOptions.RemoveEmptyEntries) != 4)
                throw new InvalidDataException("A line of ink could not be read.");
            dots[n++] = new(
                (float)(long.Parse(one[parts[0]], CultureInfo.InvariantCulture) / Fine),
                (float)(long.Parse(one[parts[1]], CultureInfo.InvariantCulture) / Fine),
                (float)(int.Parse(one[parts[2]], CultureInfo.InvariantCulture) / MostPress),
                int.Parse(one[parts[3]], CultureInfo.InvariantCulture)
            );
        }
        return dots;
    }
}
