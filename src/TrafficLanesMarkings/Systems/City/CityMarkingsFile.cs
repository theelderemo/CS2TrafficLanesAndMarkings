using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Colossal.PSI.Environment;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.City
{
    /// <summary>One junction or one road of a <see cref="CityMarkings"/> file, with its
    /// markings.</summary>
    internal sealed class MarkedPlace
    {
        /// <summary>A junction: where it is.</summary>
        public float3 position;
        /// <summary>A junction: its automatic / manual switch (MarkingNodeSettings).</summary>
        public MarkingAutoMode autoMode;
        /// <summary>A junction: how many roads it had when it was exported, as Copy counts
        /// them (MarkingClipboardUtils.RoadCount). -1 for a file written without the count.</summary>
        public int roadCount = -1;
        /// <summary>A road: where it is, as the traffic rules file names a road.</summary>
        public EdgeRecord road;
        /// <summary>What Copy takes from it; its <c>isRoad</c> says which of the two this is.</summary>
        public MarkingClipboard markings;
    }

    /// <summary>
    /// The markings of a city as they go to a file and come back: every junction and road
    /// that has markings of the player's, each with what Copy takes from it
    /// (MarkingClipboardUtils.Copy) and, for a junction, its automatic / manual switch.
    ///
    /// A junction and a road are named as in the traffic rules file (<see cref="TrafficRules"/>):
    /// a junction by its position, a road by the positions of its two ends, the middle of its
    /// curve and the name of its road type. The markings of each are the records of a marking
    /// preset file (MarkingPresetFile.AppendRecords), which name every dot by road order and
    /// dot order.
    ///
    /// A text file, one record per line, numbers in the invariant culture:
    ///   TLM city markings / version N / city NAME
    ///   junction x y z automatic|manual roads   a junction and its number of roads (left
    ///                                           out by the first files of version 1), then
    ///                                           its markings' records
    ///   road ax ay az bx by bz mx my mz NAME    a road: start, end, middle, road type; then
    ///                                           its markings' records
    ///   hide, heading, row, line, part, fill, vertex, offset, approach, gameline
    ///                                           as in a marking preset file, for the junction
    ///                                           or road above
    /// </summary>
    internal sealed class CityMarkings
    {
        public const int kFileVersion = 1;
        private const string kHeader = "TLM city markings";
        private const string kAutomatic = "automatic";
        private const string kManual = "manual";

        public string city = "";
        public readonly List<MarkedPlace> places = new List<MarkedPlace>();
        public int junctions;
        public int roads;
        /// <summary>Set by <see cref="Collect"/>: roads with markings that could not be named
        /// and were left out.</summary>
        public int unnamed;

        /// <summary>The mod's own folder under the game's user data path, next to the traffic
        /// rules (TrafficRules.Folder).</summary>
        public static string Folder => Path.Combine(EnvPath.kUserDataPath, "ModsData", nameof(TrafficLanesMarkings), "Markings");

        /// <summary>One file per city name.</summary>
        public static string PathFor(string cityName)
        {
            string name = TrafficRules.FileNameOf(cityName);
            // "nul.markings.txt" is the device to Windows, not a file.
            if (MarkingPresetFile.IsDeviceName(name)) name = "_" + name;
            return Path.Combine(Folder, name + ".markings.txt");
        }

        public void Write(string path)
        {
            var text = new StringBuilder();
            text.Append(kHeader).Append('\n');
            text.Append("version ").Append(kFileVersion).Append('\n');
            text.Append("city ").Append(city.Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
            for (int i = 0; i < places.Count; i++)
            {
                MarkedPlace place = places[i];
                if (place.markings.isRoad)
                {
                    text.Append("road");
                    TrafficRules.Add(text, place.road.start);
                    TrafficRules.Add(text, place.road.end);
                    TrafficRules.Add(text, place.road.middle);
                    text.Append(' ').Append(place.road.prefab).Append('\n');
                }
                else
                {
                    TrafficRules.Add(text.Append("junction"), place.position)
                        .Append(' ').Append(place.autoMode == MarkingAutoMode.Manual ? kManual : kAutomatic);
                    if (place.roadCount >= 0) text.Append(' ').Append(place.roadCount.ToString(CultureInfo.InvariantCulture));
                    text.Append('\n');
                }
                MarkingPresetFile.AppendRecords(text, place.markings);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Reads a file written by <see cref="Write"/>. Throws FormatException, with
        /// a message for the log, for anything that is not one.</summary>
        public static CityMarkings Read(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 2 || lines[0].Trim() != kHeader || !lines[1].StartsWith("version "))
                throw new FormatException("not a TLM city markings file");
            if (!int.TryParse(lines[1].Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
                throw new FormatException("not a TLM city markings file");
            if (version < 1 || version > kFileVersion)
                throw new FormatException($"file version {version} is not one this version of the mod reads (up to {kFileVersion})");

            var data = new CityMarkings();
            for (int n = 2; n < lines.Length; n++)
            {
                string line = lines[n].Trim();
                if (line.Length == 0) continue;
                try
                {
                    data.ReadLine(line);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
                {
                    throw new FormatException($"line {n + 1} cannot be read: '{line}'");
                }
            }
            return data;
        }

        private void ReadLine(string line)
        {
            // A city without a name: the line was trimmed.
            if (line == "city") return;
            if (line.StartsWith("city "))
            {
                city = line.Substring(5);
                return;
            }
            if (line.StartsWith("road "))
            {
                // The road type's name comes last and may have spaces in it.
                string[] e = line.Split(new[] { ' ' }, 11);
                places.Add(new MarkedPlace
                {
                    road = new EdgeRecord { start = TrafficRules.P3(e, 1), end = TrafficRules.P3(e, 4), middle = TrafficRules.P3(e, 7), prefab = e[10] },
                    markings = new MarkingClipboard { isRoad = true },
                });
                roads++;
                return;
            }
            string[] t = line.Split(MarkingPresetFile.kSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (t[0] == "junction")
            {
                if (t[4] != kAutomatic && t[4] != kManual) throw new FormatException();
                // A file written before the count was added has none, and is not checked.
                int roadCount = -1;
                if (t.Length > 5)
                {
                    roadCount = int.Parse(t[5], NumberStyles.Integer, CultureInfo.InvariantCulture);
                    if (roadCount < 0) throw new FormatException();
                }
                places.Add(new MarkedPlace
                {
                    position = TrafficRules.P3(t, 1),
                    autoMode = t[4] == kManual ? MarkingAutoMode.Manual : MarkingAutoMode.Automatic,
                    roadCount = roadCount,
                    markings = new MarkingClipboard(),
                });
                junctions++;
                return;
            }
            // A record of the markings of the junction or road above.
            if (places.Count == 0) throw new FormatException();
            MarkingPresetFile.ReadRecord(places[places.Count - 1].markings, t);
        }

        /// <summary>Gathers the city's markings: junctions first, then roads.
        /// <paramref name="owners"/> are the junctions and roads that may carry any.</summary>
        public static CityMarkings Collect(EntityManager em, PrefabSystem prefabs, string city, NativeArray<Entity> owners)
        {
            var data = new CityMarkings { city = city ?? "" };
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < owners.Length; i++)
                {
                    Entity owner = owners[i];
                    bool isRoad = MarkingClipboardUtils.IsRoad(em, owner);
                    if (isRoad != (pass == 1)) continue;
                    // Null for what is neither a junction nor a road, and for one that has
                    // nothing of the player's.
                    MarkingClipboard copied = MarkingClipboardUtils.Copy(em, owner);
                    if (copied == null) continue;
                    if (isRoad)
                    {
                        if (!TrafficRules.TryDescribe(em, prefabs, owner, out EdgeRecord road))
                        {
                            data.unnamed++;
                            continue;
                        }
                        data.places.Add(new MarkedPlace { road = road, markings = copied });
                        data.roads++;
                    }
                    else
                    {
                        data.places.Add(new MarkedPlace
                        {
                            position = em.GetComponentData<Node>(owner).m_Position,
                            // A junction without the component is automatic.
                            autoMode = em.HasComponent<MarkingNodeSettings>(owner) ? em.GetComponentData<MarkingNodeSettings>(owner).autoMode : MarkingAutoMode.Automatic,
                            roadCount = MarkingClipboardUtils.RoadCount(em, owner),
                            markings = copied,
                        });
                        data.junctions++;
                    }
                }
            }
            return data;
        }
    }

    /// <summary>
    /// Puts the markings of a <see cref="CityMarkings"/> file onto the loaded city. First every
    /// junction and road of the file is looked up by position, the way the traffic rules import
    /// does it (<see cref="TrafficRulesImporter"/>); then <see cref="Apply"/> pastes one
    /// junction's or road's markings at a time through MarkingClipboardUtils.Paste, the way
    /// round they were exported (MarkingClipboardUtils.HomeRotation). One that is not found, or
    /// that has markings already, is skipped and left as it is, and so is a junction whose
    /// number of roads is not the one the file gives for it: its markings name every dot by
    /// road order, and would land on other roads.
    /// </summary>
    internal sealed class CityMarkingsImporter
    {
        private readonly EntityManager _em;
        private readonly CityMarkings _data;
        private readonly TrafficRulesImporter _finder;
        // For each place of the file, its index among the finder's junctions or roads.
        private readonly int[] _ids;

        public int MatchedNodes => _finder.MatchedNodes;
        public int MatchedEdges => _finder.MatchedEdges;
        /// <summary>Skipped: the junction or road is not in this city.</summary>
        public int NotFound { get; private set; }
        /// <summary>Skipped: a junction that has another number of roads now than when it
        /// was exported.</summary>
        public int RoadsChanged { get; private set; }
        /// <summary>Skipped: it already has markings.</summary>
        public int Occupied { get; private set; }
        /// <summary>Skipped: none of its lines, fills or moved dots has a place there now; for
        /// a road with choices for the game's lines and nothing drawn, none of the choices
        /// has its line on the road now; or the file holds nothing for it.</summary>
        public int NoFit { get; private set; }
        /// <summary>On the junctions and roads that were pasted: lines, fills, moved dots and
        /// line choices that had no place there.</summary>
        public int PartsSkipped { get; private set; }

        public CityMarkingsImporter(EntityManager em, PrefabSystem prefabs, bool leftHandTraffic, CityMarkings data, NativeArray<Entity> worldNodes)
        {
            _em = em;
            _data = data;
            // The file's junctions and roads as a traffic rules file lists them, without rules.
            var where = new TrafficRules();
            _ids = new int[data.places.Count];
            for (int i = 0; i < _ids.Length; i++)
            {
                MarkedPlace place = data.places[i];
                if (place.markings.isRoad)
                {
                    _ids[i] = where.edges.Count;
                    where.edges.Add(place.road);
                }
                else
                {
                    _ids[i] = where.nodes.Count;
                    where.nodes.Add(place.position);
                }
            }
            _finder = new TrafficRulesImporter(em, prefabs, leftHandTraffic, where, worldNodes);
        }

        /// <summary>Pastes the markings of one junction or road of the file. False when it
        /// was skipped. <paramref name="owner"/> is the junction or road it was looked up as,
        /// Entity.Null when it is not in this city.</summary>
        public bool Apply(int index, out Entity owner)
        {
            MarkedPlace place = _data.places[index];
            MarkingClipboard markings = place.markings;
            owner = markings.isRoad ? _finder.EdgeOf(_ids[index]) : _finder.NodeOf(_ids[index]);
            // CanPaste: what was found is still a junction, or a road.
            if (owner == Entity.Null || _em.HasComponent<Deleted>(owner) || !MarkingClipboardUtils.CanPaste(_em, owner, markings))
            {
                NotFound++;
                return false;
            }
            if (!markings.isRoad && place.roadCount >= 0 && MarkingClipboardUtils.RoadCount(_em, owner) != place.roadCount)
            {
                RoadsChanged++;
                return false;
            }
            // Anything of the player's, a switch too: a paste would replace it.
            if (MarkingClipboardUtils.CanCopy(_em, owner))
            {
                Occupied++;
                return false;
            }
            if (markings.IsEmpty)
            {
                NoFit++;
                return false;
            }
            int rotation = MarkingClipboardUtils.HomeRotation(_em, owner, markings);
            // The rule of a paste by hand (MarkingClipboardUtils.TryBestRotation), at the one
            // rotation the import uses: nothing is written where none of the lines, fills or
            // moved dots has a place, nor, for a road's entry of choices for the game's lines
            // with nothing drawn, where none of the choices has its line on the road. An entry
            // of other switches only goes on as it is.
            bool choicesOnly = !markings.HasDrawings && markings.isRoad && markings.edgeLines.Count > 0;
            if (markings.HasDrawings || choicesOnly)
            {
                MarkingClipboardUtils.Preview(_em, owner, markings, rotation, out int pasted, out _, out int movedDots, out int switches);
                if (choicesOnly ? switches == 0 : pasted + movedDots == 0)
                {
                    NoFit++;
                    return false;
                }
            }
            if (!MarkingClipboardUtils.Paste(_em, owner, markings, rotation, out MarkingClipboardUtils.PasteResult result))
            {
                NotFound++;
                return false;
            }
            PartsSkipped += result.skipped;
            if (!markings.isRoad) SetAutoMode(owner, place.autoMode, result.drawn > 0);
            return true;
        }

        /// <summary>The junction's automatic / manual switch, as the panel sets it
        /// (TLMUISystem.OnSetAutoMode). A junction without the component is automatic and
        /// stays without it, unless something was drawn on it: the tool stores the switch
        /// with the first thing drawn (MarkingNodeToolSystem.EnsureNodeSettings).</summary>
        private void SetAutoMode(Entity node, MarkingAutoMode mode, bool drawn)
        {
            if (_em.HasComponent<MarkingNodeSettings>(node))
                _em.SetComponentData(node, new MarkingNodeSettings { autoMode = mode });
            else if (mode != MarkingAutoMode.Automatic || drawn)
                _em.AddComponentData(node, new MarkingNodeSettings { autoMode = mode });
        }
    }
}
