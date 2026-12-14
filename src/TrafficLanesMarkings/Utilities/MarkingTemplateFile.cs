using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Colossal.PSI.Environment;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Geometry;

namespace TrafficLanesMarkings.Utilities
{
    /// <summary>Named settings for a line, or for a fill, kept in the template file
    /// (<see cref="MarkingTemplateFile"/>). A line template holds a line style and a curvature
    /// (MarkingLine.style and curvature). A fill template holds a fill style and a fill kind,
    /// and for stripes, grid and chevron also the line style, angle and spacing
    /// (MarkingArea.styleId, fillKind, fillLineStyle, fillAngleDeg, fillSpacingM). A line
    /// template and a fill template may have the same name.</summary>
    public sealed class MarkingTemplate
    {
        public string name;
        public bool isFill;

        // A line template.
        public int style;
        public float curvature;

        // A fill template. The last three count for stripes, grid and chevron only.
        public int styleId;
        public MarkingFillKind fillKind;
        public int fillLineStyle = (int)MarkingStyle.Solid;
        public float fillAngleDeg = MarkingArea.kDefaultFillAngleDeg;
        public float fillSpacingM = MarkingArea.kDefaultFillSpacingM;

        /// <summary>A fill painted with lines: the template then holds their style, angle
        /// and spacing too.</summary>
        public bool IsLineFill => isFill && fillKind != MarkingFillKind.Surface;

        /// <summary>The same settings under another name.</summary>
        public MarkingTemplate Renamed(string to)
        {
            var copy = (MarkingTemplate)MemberwiseClone();
            copy.name = to;
            return copy;
        }
    }

    /// <summary>
    /// The line and fill templates as they go to a file and come back: one file for all of
    /// them, shared by all cities, written the way <see cref="MarkingPresetFile"/> writes a
    /// preset. Styles and fill kinds are the numbers a city save stores (append-only), so the
    /// file stays valid from one version of the mod to the next.
    ///
    /// A text file, one template per line, numbers in the invariant culture. The name comes
    /// last and may have spaces in it; it follows the preset name rules
    /// (<see cref="MarkingPresetFile.TryCleanName"/>).
    ///   TLM marking templates / version N
    ///   line style curvature NAME
    ///   fill style 0 NAME                            a surface fill
    ///   fill style kind lineStyle angle spacing NAME kind 1 stripes, 2 grid, 3 chevron
    /// </summary>
    public static class MarkingTemplateFile
    {
        public const int kFileVersion = 1;
        private const string kHeader = "TLM marking templates";

        /// <summary>In the mod's own folder under the game's user data path, next to the
        /// preset folder (MarkingPresetFile.Folder).</summary>
        public static string FilePath => Path.Combine(EnvPath.kUserDataPath, "ModsData", nameof(TrafficLanesMarkings), "MarkingTemplates.txt");

        private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        public static void Write(string path, List<MarkingTemplate> templates)
        {
            var text = new StringBuilder();
            text.Append(kHeader).Append('\n');
            text.Append("version ").Append(N(kFileVersion)).Append('\n');
            for (int i = 0; i < templates.Count; i++)
            {
                MarkingTemplate template = templates[i];
                if (!template.isFill)
                {
                    text.Append("line ").Append(N(template.style)).Append(' ').Append(F(template.curvature));
                }
                else
                {
                    text.Append("fill ").Append(N(template.styleId)).Append(' ').Append(N((int)template.fillKind));
                    if (template.IsLineFill)
                    {
                        text.Append(' ').Append(N(template.fillLineStyle)).Append(' ').Append(F(template.fillAngleDeg))
                            .Append(' ').Append(F(template.fillSpacingM));
                    }
                }
                text.Append(' ').Append(template.name).Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static int I(string token) => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static float P(string token)
        {
            float value = float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new FormatException();
            return value;
        }

        /// <summary>The next field of a record from <paramref name="at"/> on; fields are set
        /// apart by spaces or tabs.</summary>
        private static string Next(string line, ref int at)
        {
            while (at < line.Length && (line[at] == ' ' || line[at] == '\t')) at++;
            int start = at;
            while (at < line.Length && line[at] != ' ' && line[at] != '\t') at++;
            if (at == start) throw new FormatException();
            return line.Substring(start, at - start);
        }

        private static MarkingTemplate ReadRecord(string line)
        {
            int at = 0;
            var template = new MarkingTemplate();
            switch (Next(line, ref at))
            {
                case "line":
                    template.style = I(Next(line, ref at));
                    template.curvature = math.clamp(P(Next(line, ref at)), 0f, MarkingCurveBuilder.kMaxPullFactor);
                    break;
                case "fill":
                    template.isFill = true;
                    template.styleId = I(Next(line, ref at));
                    int kind = I(Next(line, ref at));
                    // How many fields follow depends on the kind.
                    if (kind < (int)MarkingFillKind.Surface || kind > (int)MarkingFillKind.Chevron) throw new FormatException();
                    template.fillKind = (MarkingFillKind)kind;
                    if (template.IsLineFill)
                    {
                        template.fillLineStyle = I(Next(line, ref at));
                        // The limits of the panel's fields (TLMUISystem.OnSetAreaFillAngle, OnSetAreaFillSpacing).
                        template.fillAngleDeg = math.clamp(P(Next(line, ref at)), 10f, 170f);
                        template.fillSpacingM = math.clamp(P(Next(line, ref at)), MarkingArea.kMinFillSpacingM, MarkingArea.kMaxFillSpacingM);
                    }
                    break;
                default:
                    throw new FormatException();
            }
            // The name comes last and may have spaces in it.
            if (!MarkingPresetFile.TryCleanName(line.Substring(at), out string name)) throw new FormatException();
            template.name = name;
            return template;
        }

        /// <summary>Index of the line or fill template of this name, or -1. Names are compared
        /// as preset names are, whatever their capitals.</summary>
        public static int IndexOf(List<MarkingTemplate> templates, bool fill, string name)
        {
            for (int i = 0; i < templates.Count; i++)
            {
                if (templates[i].isFill == fill && string.Equals(templates[i].name, name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>Reads a file written by <see cref="Write"/>. Throws FormatException, with
        /// a message for the log, for anything that is not one.</summary>
        public static List<MarkingTemplate> Read(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 2 || lines[0].Trim() != kHeader || !lines[1].StartsWith("version "))
                throw new FormatException("not a TLM marking templates file");
            if (!int.TryParse(lines[1].Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
                throw new FormatException("not a TLM marking templates file");
            if (version < 1 || version > kFileVersion)
                throw new FormatException($"file version {version} is not one this version of the mod reads (up to {kFileVersion})");

            var data = new List<MarkingTemplate>();
            for (int n = 2; n < lines.Length; n++)
            {
                string line = lines[n].Trim();
                if (line.Length == 0) continue;
                MarkingTemplate template;
                try
                {
                    template = ReadRecord(line);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException)
                {
                    throw new FormatException($"line {n + 1} cannot be read: '{line}'");
                }
                // A name written twice (the file was changed by hand): the later line counts.
                int same = IndexOf(data, template.isFill, template.name);
                if (same >= 0) data[same] = template;
                else data.Add(template);
            }
            return data;
        }
    }
}
