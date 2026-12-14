using System;
using System.Globalization;
using System.IO;
using System.Text;
using Colossal.PSI.Environment;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>A named copy of a junction's or a road's markings, kept in a file of its own
    /// (<see cref="MarkingPresetFile"/>). The name is the file's name.</summary>
    public sealed class MarkingPreset
    {
        public string name;
        public MarkingClipboard markings;
    }

    /// <summary>
    /// A marking preset as it goes to a file and comes back: a <see cref="MarkingClipboard"/>,
    /// which names every dot by road order and dot order and so holds no entity, position or
    /// name of the city it was copied in. One file per preset, shared by all cities, written
    /// the way <see cref="Systems.City.TrafficRules"/> writes its file.
    ///
    /// Line styles, fill styles, fill kinds and the modes of the game's lines are the numbers
    /// a city save stores (MarkingLine.style, MarkingArea.styleId and fillKind,
    /// MarkingEdgeLine.mode): append-only, so a file stays valid from one session and one
    /// version of the mod to the next.
    ///
    /// A text file, one record per line, numbers in the invariant culture. A dot is three
    /// numbers: its road (a road's copy: its row along the road; -1 for a dot that could not
    /// be named), its <see cref="MarkingDotRow"/> and its place in that row.
    ///   TLM marking preset / version N / kind junction|road
    ///   hide 0|1                                    the "hide the game's markings" switch
    ///   heading x z                                 road: the direction it ran on the map
    ///   row start|end metres                        road: one per row of dots, start to end
    ///   line DOT DOT style curvature
    ///   part line tStart tEnd visible style         a part of a line, by the line's number
    ///   fill style visible kind angle spacing lineStyle
    ///   vertex dot DOT edge                         the vertices of the fill above, in order:
    ///   vertex corner road L|R edge                 on a dot, on a kerb corner, or on a
    ///   vertex crossing packed edge                 crossing of two lines
    ///   offset DOT metres                           a moved dot
    ///   approach road flags                         junction: a road's crosswalk paint switch
    ///   gameline lateralMetres mode style           road: the choice for one of the game's lines
    /// </summary>
    public static class MarkingPresetFile
    {
        public const int kFileVersion = 1;
        public const string kExtension = ".marking-preset.txt";
        /// <summary>Longest name a preset is saved under.</summary>
        public const int kMaxNameLength = 48;
        private const string kHeader = "TLM marking preset";
        internal static readonly char[] kSeparators = { ' ', '\t' };

        /// <summary>The mod's own folder under the game's user data path, next to the traffic
        /// rules (TrafficRules.Folder).</summary>
        public static string Folder => Path.Combine(EnvPath.kUserDataPath, "ModsData", nameof(TrafficLanesMarkings), "MarkingPresets");

        /// <summary>One file per preset name (<see cref="TryCleanName"/>).</summary>
        public static string PathFor(string name) => Path.Combine(Folder, name + kExtension);

        /// <summary>The preset name a file stands for.</summary>
        public static string NameOf(string path)
        {
            string file = Path.GetFileName(path);
            return file.EndsWith(kExtension, StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - kExtension.Length) : file;
        }

        /// <summary>A name as typed, trimmed. False for one a preset cannot be saved under: an
        /// empty one, one longer than <see cref="kMaxNameLength"/>, one with a character a
        /// file name cannot hold, or a device name of Windows (<see cref="IsDeviceName"/>).</summary>
        public static bool TryCleanName(string typed, out string name)
        {
            name = (typed ?? "").Trim();
            return name.Length > 0 && name.Length <= kMaxNameLength && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                && !IsDeviceName(name);
        }

        private static readonly string[] kDeviceNames = { "CON", "PRN", "AUX", "NUL" };

        /// <summary>Whether Windows reads a file of this name as a device, not as a file: CON,
        /// PRN, AUX, NUL, COM1 to COM9 and LPT1 to LPT9, in any capitals. What follows the
        /// first dot does not count to Windows ("nul.txt" is the device too), so it does not
        /// count here, and the extension a file gets later does not make the name safe.</summary>
        public static bool IsDeviceName(string name)
        {
            string stem = name ?? "";
            int dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem.Substring(0, dot);
            stem = stem.Trim();
            for (int i = 0; i < kDeviceNames.Length; i++)
            {
                if (string.Equals(stem, kDeviceNames[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return stem.Length == 4 && stem[3] >= '1' && stem[3] <= '9'
                && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));
        }

        private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static char B(bool value) => value ? '1' : '0';

        private static StringBuilder Add(StringBuilder text, MarkingDotKey dot)
            => text.Append(' ').Append(N(dot.road)).Append(' ').Append(N((int)dot.row)).Append(' ').Append(N(dot.ordinal));

        public static void Write(string path, MarkingClipboard markings)
        {
            var text = new StringBuilder();
            text.Append(kHeader).Append('\n');
            text.Append("version ").Append(N(kFileVersion)).Append('\n');
            text.Append("kind ").Append(markings.isRoad ? "road" : "junction").Append('\n');
            AppendRecords(text, markings);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        /// <summary>The records of one junction's or road's markings, from "hide" on: all of a
        /// preset file after its three header lines. The export of a city's markings
        /// (Systems.City.CityMarkings) writes the same records for each junction and road.</summary>
        internal static void AppendRecords(StringBuilder text, MarkingClipboard markings)
        {
            text.Append("hide ").Append(B(markings.hideGameMarkings)).Append('\n');
            if (markings.isRoad)
            {
                text.Append("heading ").Append(F(markings.heading.x)).Append(' ').Append(F(markings.heading.y)).Append('\n');
                for (int i = 0; i < markings.rows.Count; i++)
                    text.Append("row ").Append(markings.rows[i].fromEnd ? "end" : "start").Append(' ').Append(F(markings.rows[i].distanceM)).Append('\n');
            }
            for (int i = 0; i < markings.lines.Count; i++)
            {
                var line = markings.lines[i];
                Add(Add(text.Append("line"), line.a), line.b).Append(' ').Append(N(line.style)).Append(' ').Append(F(line.curvature)).Append('\n');
            }
            for (int i = 0; i < markings.segments.Count; i++)
            {
                var part = markings.segments[i];
                text.Append("part ").Append(N(part.lineIndex)).Append(' ').Append(F(part.tStart)).Append(' ').Append(F(part.tEnd))
                    .Append(' ').Append(B(part.visible)).Append(' ').Append(N(part.style)).Append('\n');
            }
            for (int a = 0; a < markings.areas.Count; a++)
            {
                var area = markings.areas[a];
                text.Append("fill ").Append(N(area.styleId)).Append(' ').Append(B(area.visible)).Append(' ').Append(N((int)area.fillKind))
                    .Append(' ').Append(F(area.fillAngleDeg)).Append(' ').Append(F(area.fillSpacingM)).Append(' ').Append(N(area.fillLineStyle)).Append('\n');
                for (int v = 0; v < area.vertexCount; v++)
                {
                    var vertex = markings.vertices[area.firstVertex + v];
                    switch (vertex.kind)
                    {
                        case AreaAnchorKind.NodeCorner:
                            text.Append("vertex corner ").Append(N(vertex.cornerRoad)).Append(' ').Append(vertex.cornerRight ? 'R' : 'L');
                            break;
                        case AreaAnchorKind.LineIntersection:
                            text.Append("vertex crossing ").Append(N(vertex.crossing));
                            break;
                        case AreaAnchorKind.LaneEndpoint:
                            Add(text.Append("vertex dot"), vertex.dot);
                            break;
                        default:
                            // An anchor of a kind this version does not know: a dot nothing
                            // matches, so the fill is skipped on paste, as it is from a copy.
                            Add(text.Append("vertex dot"), MarkingDotKey.None);
                            break;
                    }
                    text.Append(' ').Append(N((int)vertex.edgeToNext)).Append('\n');
                }
            }
            for (int i = 0; i < markings.offsets.Count; i++)
                Add(text.Append("offset"), markings.offsets[i].dot).Append(' ').Append(F(markings.offsets[i].offsetM)).Append('\n');
            for (int i = 0; i < markings.approaches.Count; i++)
                text.Append("approach ").Append(N(markings.approaches[i].road)).Append(' ').Append(N((int)markings.approaches[i].flags)).Append('\n');
            for (int i = 0; i < markings.edgeLines.Count; i++)
            {
                var choice = markings.edgeLines[i];
                text.Append("gameline ").Append(F(choice.lateralM)).Append(' ').Append(N((int)choice.mode)).Append(' ').Append(N(choice.style)).Append('\n');
            }
        }

        private static int I(string token) => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static byte Y(string token) => byte.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static float P(string token)
        {
            float value = float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new FormatException();
            return value;
        }

        private static bool L(string token)
        {
            if (token == "1") return true;
            if (token == "0") return false;
            throw new FormatException();
        }

        private static MarkingDotKey Dot(string[] t, int at)
        {
            int road = I(t[at]);
            int row = I(t[at + 1]);
            // Paste indexes a road's rows by this.
            if (road < -1 || row < (int)MarkingDotRow.Main || row > (int)MarkingDotRow.Setback) throw new FormatException();
            return new MarkingDotKey { road = road, row = (MarkingDotRow)row, ordinal = I(t[at + 2]) };
        }

        private static AreaEdgeKind EdgeKind(string token)
        {
            byte kind = Y(token);
            if (kind > (byte)AreaEdgeKind.LineBezier) throw new FormatException();
            return (AreaEdgeKind)kind;
        }

        /// <summary>Reads a file written by <see cref="Write"/>. Throws FormatException, with
        /// a message for the log, for anything that is not one.</summary>
        public static MarkingClipboard Read(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 3 || lines[0].Trim() != kHeader || !lines[1].StartsWith("version ") || !lines[2].StartsWith("kind "))
                throw new FormatException("not a TLM marking preset file");
            if (!int.TryParse(lines[1].Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
                throw new FormatException("not a TLM marking preset file");
            if (version < 1 || version > kFileVersion)
                throw new FormatException($"file version {version} is not one this version of the mod reads (up to {kFileVersion})");

            var data = new MarkingClipboard();
            switch (lines[2].Substring(5).Trim())
            {
                case "junction": break;
                case "road": data.isRoad = true; break;
                default: throw new FormatException($"line 3 cannot be read: '{lines[2].Trim()}'");
            }
            for (int n = 3; n < lines.Length; n++)
            {
                string line = lines[n].Trim();
                if (line.Length == 0) continue;
                try
                {
                    ReadRecord(data, line.Split(kSeparators, StringSplitOptions.RemoveEmptyEntries));
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
                {
                    throw new FormatException($"line {n + 1} cannot be read: '{line}'");
                }
            }
            // Pasting a copy of nothing would only clear what is drawn.
            if (data.IsEmpty) throw new FormatException("the file holds no markings");
            return data;
        }

        /// <summary>Reads one record written by <see cref="AppendRecords"/>, split at
        /// <see cref="kSeparators"/>, into <paramref name="data"/>, whose kind (junction or
        /// road) is set already. Throws FormatException, OverflowException or
        /// IndexOutOfRangeException for a line that is not one.</summary>
        internal static void ReadRecord(MarkingClipboard data, string[] t)
        {
            switch (t[0])
            {
                case "hide":
                    data.hideGameMarkings = L(t[1]);
                    break;
                case "heading":
                    if (!data.isRoad) throw new FormatException();
                    data.heading = new float2(P(t[1]), P(t[2]));
                    break;
                case "row":
                    if (!data.isRoad || (t[1] != "start" && t[1] != "end")) throw new FormatException();
                    data.rows.Add(new MarkingClipboard.Row { fromEnd = t[1] == "end", distanceM = math.max(0f, P(t[2])) });
                    break;
                case "line":
                    data.lines.Add(new MarkingClipboard.Line { a = Dot(t, 1), b = Dot(t, 4), style = I(t[7]), curvature = P(t[8]) });
                    break;
                case "part":
                    data.segments.Add(new MarkingSegment
                    {
                        lineIndex = I(t[1]),
                        tStart = math.saturate(P(t[2])),
                        tEnd = math.saturate(P(t[3])),
                        visible = L(t[4]),
                        style = I(t[5]),
                    });
                    break;
                case "fill":
                    data.areas.Add(new MarkingArea
                    {
                        styleId = I(t[1]),
                        visible = L(t[2]),
                        // Its vertices are the "vertex" records that follow.
                        firstVertex = data.vertices.Count,
                        vertexCount = 0,
                        fillKind = (MarkingFillKind)Y(t[3]),
                        fillAngleDeg = P(t[4]),
                        fillSpacingM = math.clamp(P(t[5]), MarkingArea.kMinFillSpacingM, MarkingArea.kMaxFillSpacingM),
                        fillLineStyle = I(t[6]),
                    });
                    break;
                case "vertex":
                    if (data.areas.Count == 0) throw new FormatException();
                    var vertex = new MarkingClipboard.Vertex { dot = MarkingDotKey.None, cornerRoad = -1 };
                    switch (t[1])
                    {
                        case "dot":
                            vertex.kind = AreaAnchorKind.LaneEndpoint;
                            vertex.dot = Dot(t, 2);
                            vertex.edgeToNext = EdgeKind(t[5]);
                            break;
                        case "corner":
                            if (data.isRoad || (t[3] != "L" && t[3] != "R")) throw new FormatException();
                            vertex.kind = AreaAnchorKind.NodeCorner;
                            vertex.cornerRoad = I(t[2]);
                            vertex.cornerRight = t[3] == "R";
                            vertex.edgeToNext = EdgeKind(t[4]);
                            break;
                        case "crossing":
                            vertex.kind = AreaAnchorKind.LineIntersection;
                            vertex.crossing = I(t[2]);
                            vertex.edgeToNext = EdgeKind(t[3]);
                            break;
                        default:
                            throw new FormatException();
                    }
                    data.vertices.Add(vertex);
                    var area = data.areas[data.areas.Count - 1];
                    area.vertexCount++;
                    data.areas[data.areas.Count - 1] = area;
                    break;
                case "offset":
                    data.offsets.Add(new MarkingClipboard.DotOffset
                    {
                        dot = Dot(t, 1),
                        offsetM = math.clamp(P(t[4]), -MarkingPointOffset.kMaxOffsetM, MarkingPointOffset.kMaxOffsetM),
                    });
                    break;
                case "approach":
                    if (data.isRoad) throw new FormatException();
                    data.approaches.Add(new MarkingClipboard.Approach { road = I(t[1]), flags = (MarkingApproachFlags)Y(t[2]) });
                    break;
                case "gameline":
                    if (!data.isRoad) throw new FormatException();
                    data.edgeLines.Add(new MarkingClipboard.EdgeLine { lateralM = P(t[1]), mode = (MarkingEdgeLineMode)Y(t[2]), style = I(t[3]) });
                    break;
                default:
                    throw new FormatException();
            }
        }
    }
}
