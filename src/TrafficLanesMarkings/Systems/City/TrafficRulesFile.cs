using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Colossal.Mathematics;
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
    internal enum RuleKind
    {
        Lights,
        Connector,
        Arrow,
        Sign,
        Junction,
        Crossing,
        Speed,
        Parking,
        Vehicles,
    }

    /// <summary>One rule of the file. Which fields count depends on the kind; nodes and edges
    /// are indices into the file's own lists, -1 for none.</summary>
    internal struct RuleRecord
    {
        public RuleKind kind;
        public int node;
        public int edge;
        public int edge2;
        public int lane;
        public int lane2;
        public int value;
        public float speed;
        public uint signature;
        public uint signature2;
    }

    internal struct EdgeRecord
    {
        public float3 start;
        public float3 end;
        public float3 middle;
        public string prefab;
    }

    /// <summary>
    /// The traffic rules of a city as they go to a file and come back: everything the traffic
    /// tools store, without the markings.
    ///
    /// Entities do not keep their numbers from one load to the next, so the file names a
    /// junction by its position, and a road by the positions of its two ends, the middle of
    /// its curve and the name of its road type. A lane is its index in the road's lane
    /// layout plus the fingerprint of that layout (LaneConnectorUtils.Signature), which is
    /// built from the road type only and so is the same in any city.
    ///
    /// A text file, one record per line, numbers in the invariant culture:
    ///   TLM traffic rules / version N / city NAME
    ///   N id x y z                              a junction
    ///   E id ax ay az bx by bz mx my mz NAME    a road: start, end, middle, road type
    ///   lights node 0|1                         traffic lights removed | added
    ///   connector node edge lane sig edge lane sig
    ///   arrow node edge lane directions sig
    ///   sign node edge type
    ///   rule node edge flags
    ///   crossing node edge 1|2                  crossing added | removed
    ///   speed edge lane metresPerSecond sig     lane -1 = the whole road
    ///   parking edge sides
    ///   vehicles edge lane kinds sig
    /// The numbers behind directions, type, flags, sides and kinds are TLM's own saved enums.
    /// </summary>
    internal sealed class TrafficRules
    {
        public const int kFileVersion = 1;
        private const string kHeader = "TLM traffic rules";

        public string city = "";
        public readonly List<float3> nodes = new List<float3>();
        public readonly List<EdgeRecord> edges = new List<EdgeRecord>();
        public readonly List<RuleRecord> rules = new List<RuleRecord>();
        /// <summary>Lines of a kind this version does not know; they count as skipped.</summary>
        public int unknownLines;

        /// <summary>The mod's own folder under the game's user data path, which is where the
        /// game writes its own exports (EnvPath.kUserDataPath).</summary>
        public static string Folder => Path.Combine(EnvPath.kUserDataPath, "ModsData", nameof(TrafficLanesMarkings), "TrafficRules");

        /// <summary>One file per city name.</summary>
        public static string PathFor(string cityName)
        {
            string name = FileNameOf(cityName);
            // "nul.traffic-rules.txt" is the device to Windows, not a file.
            if (MarkingPresetFile.IsDeviceName(name)) name = "_" + name;
            return Path.Combine(Folder, name + ".traffic-rules.txt");
        }

        /// <summary>A city's name as the start of a file name: characters a file name cannot
        /// hold are replaced, and a city without a name is "City". Also the markings export's
        /// (<see cref="CityMarkings.PathFor"/>).</summary>
        internal static string FileNameOf(string cityName)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var clean = new StringBuilder();
            foreach (char c in cityName ?? "")
                clean.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            string name = clean.ToString().Trim();
            if (name.Length == 0) name = "City";
            return name;
        }

        private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        internal static StringBuilder Add(StringBuilder text, float3 value)
            => text.Append(' ').Append(F(value.x)).Append(' ').Append(F(value.y)).Append(' ').Append(F(value.z));

        public void Write(string path)
        {
            var text = new StringBuilder();
            text.Append(kHeader).Append('\n');
            text.Append("version ").Append(kFileVersion).Append('\n');
            text.Append("city ").Append(city.Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
            for (int i = 0; i < nodes.Count; i++)
                Add(text.Append("N ").Append(i), nodes[i]).Append('\n');
            for (int i = 0; i < edges.Count; i++)
            {
                text.Append("E ").Append(i);
                Add(text, edges[i].start);
                Add(text, edges[i].end);
                Add(text, edges[i].middle);
                text.Append(' ').Append(edges[i].prefab).Append('\n');
            }
            for (int i = 0; i < rules.Count; i++)
            {
                RuleRecord r = rules[i];
                switch (r.kind)
                {
                    case RuleKind.Lights:
                        text.Append("lights ").Append(r.node).Append(' ').Append(r.value);
                        break;
                    case RuleKind.Connector:
                        text.Append("connector ").Append(r.node).Append(' ').Append(r.edge).Append(' ').Append(r.lane).Append(' ').Append(r.signature)
                            .Append(' ').Append(r.edge2).Append(' ').Append(r.lane2).Append(' ').Append(r.signature2);
                        break;
                    case RuleKind.Arrow:
                        text.Append("arrow ").Append(r.node).Append(' ').Append(r.edge).Append(' ').Append(r.lane).Append(' ').Append(r.value).Append(' ').Append(r.signature);
                        break;
                    case RuleKind.Sign:
                        text.Append("sign ").Append(r.node).Append(' ').Append(r.edge).Append(' ').Append(r.value);
                        break;
                    case RuleKind.Junction:
                        text.Append("rule ").Append(r.node).Append(' ').Append(r.edge).Append(' ').Append(r.value);
                        break;
                    case RuleKind.Crossing:
                        text.Append("crossing ").Append(r.node).Append(' ').Append(r.edge).Append(' ').Append(r.value);
                        break;
                    case RuleKind.Speed:
                        text.Append("speed ").Append(r.edge).Append(' ').Append(r.lane).Append(' ').Append(F(r.speed)).Append(' ').Append(r.signature);
                        break;
                    case RuleKind.Parking:
                        text.Append("parking ").Append(r.edge).Append(' ').Append(r.value);
                        break;
                    case RuleKind.Vehicles:
                        text.Append("vehicles ").Append(r.edge).Append(' ').Append(r.lane).Append(' ').Append(r.value).Append(' ').Append(r.signature);
                        break;
                }
                text.Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static int I(string token) => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static uint U(string token) => uint.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static float P(string token) => float.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);

        internal static float3 P3(string[] t, int at) => new float3(P(t[at]), P(t[at + 1]), P(t[at + 2]));

        /// <summary>A road as the file names it: the positions of its two ends, the middle of
        /// its curve and the name of its road type. False for one that cannot be named (it is
        /// being removed, or is not a whole road).</summary>
        internal static bool TryDescribe(EntityManager em, PrefabSystem prefabs, Entity entity, out EdgeRecord record)
        {
            record = default;
            if (!em.Exists(entity) || !em.HasComponent<Edge>(entity) || !em.HasComponent<Curve>(entity) || !em.HasComponent<PrefabRef>(entity) || em.HasComponent<Deleted>(entity))
                return false;
            Edge ends = em.GetComponentData<Edge>(entity);
            if (!em.HasComponent<Node>(ends.m_Start) || !em.HasComponent<Node>(ends.m_End)) return false;
            record = new EdgeRecord
            {
                start = em.GetComponentData<Node>(ends.m_Start).m_Position,
                end = em.GetComponentData<Node>(ends.m_End).m_Position,
                middle = MathUtils.Position(em.GetComponentData<Curve>(entity).m_Bezier, 0.5f),
                prefab = prefabs.GetPrefabName(em.GetComponentData<PrefabRef>(entity).m_Prefab),
            };
            return true;
        }

        /// <summary>Reads a file written by <see cref="Write"/>. Throws FormatException, with
        /// a message for the log, for anything that is not one.</summary>
        public static TrafficRules Read(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 2 || lines[0].Trim() != kHeader || !lines[1].StartsWith("version "))
                throw new FormatException("not a TLM traffic rules file");
            // TryParse: a number too large for an int is not a file of ours either.
            if (!int.TryParse(lines[1].Substring(8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version))
                throw new FormatException("not a TLM traffic rules file");
            if (version < 1 || version > kFileVersion)
                throw new FormatException($"file version {version} is not one this version of the mod reads (up to {kFileVersion})");

            var data = new TrafficRules();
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
            if (line.StartsWith("city "))
            {
                city = line.Substring(5);
                return;
            }
            if (line.StartsWith("E "))
            {
                // The road type's name comes last and may have spaces in it.
                string[] e = line.Split(new[] { ' ' }, 12);
                if (I(e[1]) != edges.Count) throw new FormatException();
                edges.Add(new EdgeRecord { start = P3(e, 2), end = P3(e, 5), middle = P3(e, 8), prefab = e[11] });
                return;
            }
            string[] t = line.Split(' ');
            switch (t[0])
            {
                case "N":
                    if (I(t[1]) != nodes.Count) throw new FormatException();
                    nodes.Add(P3(t, 2));
                    break;
                case "lights":
                    rules.Add(new RuleRecord { kind = RuleKind.Lights, node = I(t[1]), edge = -1, edge2 = -1, value = I(t[2]) });
                    break;
                case "connector":
                    rules.Add(new RuleRecord { kind = RuleKind.Connector, node = I(t[1]), edge = I(t[2]), lane = I(t[3]), signature = U(t[4]), edge2 = I(t[5]), lane2 = I(t[6]), signature2 = U(t[7]) });
                    break;
                case "arrow":
                    rules.Add(new RuleRecord { kind = RuleKind.Arrow, node = I(t[1]), edge = I(t[2]), edge2 = -1, lane = I(t[3]), value = I(t[4]), signature = U(t[5]) });
                    break;
                case "sign":
                    rules.Add(new RuleRecord { kind = RuleKind.Sign, node = I(t[1]), edge = I(t[2]), edge2 = -1, value = I(t[3]) });
                    break;
                case "rule":
                    rules.Add(new RuleRecord { kind = RuleKind.Junction, node = I(t[1]), edge = I(t[2]), edge2 = -1, value = I(t[3]) });
                    break;
                case "crossing":
                    rules.Add(new RuleRecord { kind = RuleKind.Crossing, node = I(t[1]), edge = I(t[2]), edge2 = -1, value = I(t[3]) });
                    break;
                case "speed":
                    rules.Add(new RuleRecord { kind = RuleKind.Speed, node = -1, edge = I(t[1]), edge2 = -1, lane = I(t[2]), speed = P(t[3]), signature = U(t[4]) });
                    break;
                case "parking":
                    rules.Add(new RuleRecord { kind = RuleKind.Parking, node = -1, edge = I(t[1]), edge2 = -1, value = I(t[2]) });
                    break;
                case "vehicles":
                    rules.Add(new RuleRecord { kind = RuleKind.Vehicles, node = -1, edge = I(t[1]), edge2 = -1, lane = I(t[2]), value = I(t[3]), signature = U(t[4]) });
                    break;
                default:
                    unknownLines++;
                    break;
            }
        }

        /// <summary>Gathers the city's rules. <paramref name="worldNodes"/> and
        /// <paramref name="worldEdges"/> are the nodes and edges that may carry any.</summary>
        public static TrafficRules Collect(EntityManager em, PrefabSystem prefabs, bool leftHandTraffic, string city, NativeArray<Entity> worldNodes, NativeArray<Entity> worldEdges)
        {
            var data = new TrafficRules { city = city ?? "" };
            var nodeIds = new Dictionary<Entity, int>();
            var edgeIds = new Dictionary<Entity, int>();
            var approaches = new List<Approach>();

            int NodeId(Entity entity)
            {
                if (nodeIds.TryGetValue(entity, out int id)) return id;
                id = -1;
                if (em.Exists(entity) && em.HasComponent<Node>(entity))
                {
                    id = data.nodes.Count;
                    data.nodes.Add(em.GetComponentData<Node>(entity).m_Position);
                }
                nodeIds.Add(entity, id);
                return id;
            }

            int EdgeId(Entity entity)
            {
                if (edgeIds.TryGetValue(entity, out int id)) return id;
                id = -1;
                if (TryDescribe(em, prefabs, entity, out EdgeRecord record))
                {
                    id = data.edges.Count;
                    data.edges.Add(record);
                }
                edgeIds.Add(entity, id);
                return id;
            }

            for (int n = 0; n < worldNodes.Length; n++)
            {
                Entity node = worldNodes[n];
                if (em.HasComponent<Upgraded>(node))
                {
                    var general = em.GetComponentData<Upgraded>(node).m_Flags.m_General;
                    if ((general & CompositionFlags.General.TrafficLights) != 0)
                        data.rules.Add(new RuleRecord { kind = RuleKind.Lights, node = NodeId(node), edge = -1, edge2 = -1, value = 1 });
                    else if ((general & CompositionFlags.General.RemoveTrafficLights) != 0)
                        data.rules.Add(new RuleRecord { kind = RuleKind.Lights, node = NodeId(node), edge = -1, edge2 = -1, value = 0 });
                }
                if (em.HasBuffer<LaneConnector>(node))
                {
                    var connectors = em.GetBuffer<LaneConnector>(node, isReadOnly: true);
                    for (int i = 0; i < connectors.Length; i++)
                    {
                        LaneConnector c = connectors[i];
                        int source = EdgeId(c.sourceEdge), target = EdgeId(c.targetEdge);
                        if (source < 0 || target < 0) continue;
                        data.rules.Add(new RuleRecord
                        {
                            kind = RuleKind.Connector, node = NodeId(node),
                            edge = source, lane = c.sourceLane, signature = c.sourceSignature,
                            edge2 = target, lane2 = c.targetLane, signature2 = c.targetSignature,
                        });
                    }
                }
                if (em.HasBuffer<LaneArrow>(node))
                {
                    var arrows = em.GetBuffer<LaneArrow>(node, isReadOnly: true);
                    for (int i = 0; i < arrows.Length; i++)
                    {
                        int edge = EdgeId(arrows[i].edge);
                        if (edge < 0) continue;
                        data.rules.Add(new RuleRecord { kind = RuleKind.Arrow, node = NodeId(node), edge = edge, edge2 = -1, lane = arrows[i].lane, value = (int)arrows[i].directions, signature = arrows[i].signature });
                    }
                }
                if (em.HasBuffer<PrioritySign>(node))
                {
                    var signs = em.GetBuffer<PrioritySign>(node, isReadOnly: true);
                    for (int i = 0; i < signs.Length; i++)
                    {
                        int edge = EdgeId(signs[i].edge);
                        if (edge < 0) continue;
                        data.rules.Add(new RuleRecord { kind = RuleKind.Sign, node = NodeId(node), edge = edge, edge2 = -1, value = (int)signs[i].sign });
                    }
                }
                if (em.HasBuffer<JunctionRule>(node))
                {
                    var junctionRules = em.GetBuffer<JunctionRule>(node, isReadOnly: true);
                    for (int i = 0; i < junctionRules.Length; i++)
                    {
                        int edge = EdgeId(junctionRules[i].edge);
                        if (edge < 0) continue;
                        data.rules.Add(new RuleRecord { kind = RuleKind.Junction, node = NodeId(node), edge = edge, edge2 = -1, value = (int)junctionRules[i].flags });
                    }
                }
            }

            for (int n = 0; n < worldEdges.Length; n++)
            {
                Entity edge = worldEdges[n];
                bool hasLimits = em.HasBuffer<SpeedLimit>(edge);
                bool hasBan = em.HasComponent<ParkingBan>(edge);
                bool hasRestrictions = em.HasBuffer<VehicleRestriction>(edge);
                approaches.Clear();
                CrosswalkUtils.CollectOverrides(em, edge, leftHandTraffic, approaches);
                if (!hasLimits && !hasBan && !hasRestrictions && approaches.Count == 0) continue;
                int id = EdgeId(edge);
                if (id < 0) continue;

                for (int i = 0; i < approaches.Count; i++)
                    data.rules.Add(new RuleRecord { kind = RuleKind.Crossing, node = NodeId(approaches[i].node), edge = id, edge2 = -1, value = approaches[i].crossing == CrossingState.Added ? 1 : 2 });
                if (hasLimits)
                {
                    // The whole-road limit first: setting it on import clears the lanes'.
                    var limits = em.GetBuffer<SpeedLimit>(edge, isReadOnly: true);
                    for (int pass = 0; pass < 2; pass++)
                    {
                        for (int i = 0; i < limits.Length; i++)
                        {
                            if ((limits[i].lane == SpeedLimit.kWholeRoad) != (pass == 0)) continue;
                            data.rules.Add(new RuleRecord { kind = RuleKind.Speed, node = -1, edge = id, edge2 = -1, lane = limits[i].lane, speed = limits[i].speed, signature = limits[i].signature });
                        }
                    }
                }
                if (hasBan)
                    data.rules.Add(new RuleRecord { kind = RuleKind.Parking, node = -1, edge = id, edge2 = -1, value = (int)em.GetComponentData<ParkingBan>(edge).sides });
                if (hasRestrictions)
                {
                    var restrictions = em.GetBuffer<VehicleRestriction>(edge, isReadOnly: true);
                    for (int i = 0; i < restrictions.Length; i++)
                        data.rules.Add(new RuleRecord { kind = RuleKind.Vehicles, node = -1, edge = id, edge2 = -1, lane = restrictions[i].lane, value = (int)restrictions[i].banned, signature = restrictions[i].signature });
                }
            }
            return data;
        }
    }

    /// <summary>
    /// Puts the rules of a <see cref="TrafficRules"/> file onto the loaded city. First every
    /// junction and road of the file is looked up by position; then <see cref="Apply"/> writes
    /// one rule at a time through the tools' own utilities, so each is checked and stored
    /// exactly as if the player had set it. A rule whose junction, road or lane layout is not
    /// found is skipped.
    /// </summary>
    internal sealed class TrafficRulesImporter
    {
        // Positions in the same city are identical; the tolerance only has to absorb rounding.
        private const float kNodeToleranceM = 0.5f;
        private const float kMiddleToleranceM = 1f;

        private readonly EntityManager _em;
        private readonly TrafficRules _data;
        private readonly bool _leftHandTraffic;
        private readonly Entity[] _nodes;
        private readonly Entity[] _edges;
        private readonly List<LaneEnd> _ends = new List<LaneEnd>();
        private readonly List<ParkingSide> _parkingScratch = new List<ParkingSide>();
        private Entity _endsNode;
        private bool _endsUsable;

        public int MatchedNodes { get; private set; }
        public int MatchedEdges { get; private set; }

        public TrafficRulesImporter(EntityManager em, PrefabSystem prefabs, bool leftHandTraffic, TrafficRules data, NativeArray<Entity> worldNodes)
        {
            _em = em;
            _data = data;
            _leftHandTraffic = leftHandTraffic;
            _nodes = new Entity[data.nodes.Count];
            _edges = new Entity[data.edges.Count];

            // Only the nodes near a position the file names are indexed.
            var cells = new Dictionary<long, List<Entity>>();
            for (int i = 0; i < data.nodes.Count; i++) Want(cells, data.nodes[i]);
            for (int i = 0; i < data.edges.Count; i++)
            {
                Want(cells, data.edges[i].start);
                Want(cells, data.edges[i].end);
            }
            for (int i = 0; i < worldNodes.Length; i++)
            {
                float3 position = em.GetComponentData<Node>(worldNodes[i]).m_Position;
                if (cells.TryGetValue(Cell(position, 0, 0), out var list)) list.Add(worldNodes[i]);
            }

            for (int i = 0; i < _nodes.Length; i++)
            {
                _nodes[i] = FindNode(cells, data.nodes[i]);
                if (_nodes[i] != Entity.Null) MatchedNodes++;
            }
            var names = new Dictionary<Entity, string>();
            for (int i = 0; i < _edges.Length; i++)
            {
                _edges[i] = FindEdge(cells, prefabs, names, data.edges[i]);
                if (_edges[i] != Entity.Null) MatchedEdges++;
            }
        }

        private static long Cell(float3 position, int dx, int dz)
        {
            long x = (long)math.floor(position.x) + dx;
            long z = (long)math.floor(position.z) + dz;
            return (x << 32) ^ (z & 0xFFFFFFFFL);
        }

        private static void Want(Dictionary<long, List<Entity>> cells, float3 position)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    long key = Cell(position, dx, dz);
                    if (!cells.ContainsKey(key)) cells.Add(key, new List<Entity>());
                }
            }
        }

        private Entity FindNode(Dictionary<long, List<Entity>> cells, float3 position)
        {
            Entity best = Entity.Null;
            float bestDistance = kNodeToleranceM;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!cells.TryGetValue(Cell(position, dx, dz), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        float distance = math.distance(_em.GetComponentData<Node>(list[i]).m_Position, position);
                        if (distance <= bestDistance)
                        {
                            best = list[i];
                            bestDistance = distance;
                        }
                    }
                }
            }
            return best;
        }

        private Entity FindEdge(Dictionary<long, List<Entity>> cells, PrefabSystem prefabs, Dictionary<Entity, string> names, EdgeRecord record)
        {
            Entity start = FindNode(cells, record.start);
            Entity end = FindNode(cells, record.end);
            if (start == Entity.Null || end == Entity.Null || !_em.HasBuffer<ConnectedEdge>(start)) return Entity.Null;

            var connected = _em.GetBuffer<ConnectedEdge>(start, isReadOnly: true);
            for (int i = 0; i < connected.Length; i++)
            {
                Entity edge = connected[i].m_Edge;
                if (!_em.HasComponent<Edge>(edge) || !_em.HasComponent<Curve>(edge) || !_em.HasComponent<PrefabRef>(edge) || _em.HasComponent<Deleted>(edge)) continue;
                // Start and end in the file's order: lane indices follow the edge's direction.
                Edge ends = _em.GetComponentData<Edge>(edge);
                if (ends.m_Start != start || ends.m_End != end) continue;
                if (math.distance(MathUtils.Position(_em.GetComponentData<Curve>(edge).m_Bezier, 0.5f), record.middle) > kMiddleToleranceM) continue;

                Entity prefab = _em.GetComponentData<PrefabRef>(edge).m_Prefab;
                if (!names.TryGetValue(prefab, out string name))
                {
                    name = prefabs.GetPrefabName(prefab);
                    names.Add(prefab, name);
                }
                if (name == record.prefab) return edge;
            }
            return Entity.Null;
        }

        /// <summary>Call before each frame's batch: the junctions touched in the last one
        /// have new lanes by now.</summary>
        public void BeginBatch()
        {
            _endsNode = Entity.Null;
        }

        /// <summary>The junction found for the file's junction of this index, or Null. Public,
        /// as <see cref="EdgeOf"/>, for the markings import, which finds its junctions and
        /// roads through this class (<see cref="CityMarkingsImporter"/>).</summary>
        public Entity NodeOf(int index) => index >= 0 && index < _nodes.Length && _em.Exists(_nodes[index]) ? _nodes[index] : Entity.Null;

        /// <summary>The road found for the file's road of this index, or Null.</summary>
        public Entity EdgeOf(int index) => index >= 0 && index < _edges.Length && _em.Exists(_edges[index]) ? _edges[index] : Entity.Null;

        private bool Meets(Entity node, Entity edge)
        {
            Edge ends = _em.GetComponentData<Edge>(edge);
            return ends.m_Start == node || ends.m_End == node;
        }

        private bool CollectEnds(Entity node)
        {
            if (node != _endsNode)
            {
                _endsNode = node;
                _endsUsable = LaneConnectorUtils.CollectLaneEnds(_em, node, _ends);
            }
            return _endsUsable;
        }

        private int FindEnd(Entity edge, int lane, bool isSource)
        {
            for (int i = 0; i < _ends.Count; i++)
            {
                if (_ends[i].isSource == isSource && _ends[i].edge == edge && _ends[i].laneIndex == lane) return i;
            }
            return -1;
        }

        /// <summary>Writes one rule. False when it was skipped.</summary>
        public bool Apply(int ruleIndex)
        {
            RuleRecord rule = _data.rules[ruleIndex];
            Entity node = NodeOf(rule.node);
            Entity edge = EdgeOf(rule.edge);
            switch (rule.kind)
            {
                case RuleKind.Lights:
                {
                    if (node == Entity.Null) return false;
                    bool want = rule.value != 0;
                    switch (TrafficLightUtils.GetState(_em, node))
                    {
                        case JunctionLightState.On: return want || TrafficLightUtils.SetLights(_em, node, false);
                        case JunctionLightState.Off: return !want || TrafficLightUtils.SetLights(_em, node, true);
                    }
                    return false;
                }
                case RuleKind.Connector:
                {
                    Entity target = EdgeOf(rule.edge2);
                    if (node == Entity.Null || edge == Entity.Null || target == Entity.Null) return false;
                    if (LaneConnectorUtils.Signature(_em, edge) != rule.signature || LaneConnectorUtils.Signature(_em, target) != rule.signature2) return false;
                    if (!CollectEnds(node)) return false;
                    int from = FindEnd(edge, rule.lane, isSource: true);
                    int to = FindEnd(target, rule.lane2, isSource: false);
                    if (from < 0 || to < 0) return false;
                    LaneEnd source = _ends[from];
                    LaneEnd destination = _ends[to];
                    if ((source.roadTypes & destination.roadTypes) == 0) return false;
                    if (!LaneConnectorUtils.IsConnected(_em, node, source, destination))
                        LaneConnectorUtils.Toggle(_em, node, source, destination);
                    return true;
                }
                case RuleKind.Arrow:
                {
                    ArrowDirection directions = (ArrowDirection)rule.value & (ArrowDirection.Left | ArrowDirection.Forward | ArrowDirection.Right);
                    if (node == Entity.Null || edge == Entity.Null || directions == ArrowDirection.None) return false;
                    if (LaneConnectorUtils.Signature(_em, edge) != rule.signature || !CollectEnds(node)) return false;
                    int from = FindEnd(edge, rule.lane, isSource: true);
                    if (from < 0) return false;
                    LaneArrowUtils.Set(_em, node, _ends[from], directions);
                    return true;
                }
                case RuleKind.Sign:
                {
                    if (node == Entity.Null || edge == Entity.Null || !Meets(node, edge)) return false;
                    if (rule.value < (int)PrioritySignType.Priority || rule.value > (int)PrioritySignType.Stop) return false;
                    SignNodeState state = PrioritySignUtils.GetState(_em, node);
                    if (state == SignNodeState.NotEligible || state == SignNodeState.Roundabout) return false;
                    PrioritySignUtils.Set(_em, node, edge, (PrioritySignType)rule.value);
                    return true;
                }
                case RuleKind.Junction:
                {
                    JunctionRuleFlags flags = (JunctionRuleFlags)rule.value & (JunctionRuleFlags.Lanes | JunctionRuleFlags.TurnOnRed);
                    if (node == Entity.Null || edge == Entity.Null || flags == JunctionRuleFlags.None || !Meets(node, edge)) return false;
                    if (LaneConnectorUtils.GetState(_em, node) != ConnectorNodeState.Usable) return false;
                    JunctionRuleUtils.Set(_em, node, edge, flags);
                    return true;
                }
                case RuleKind.Crossing:
                {
                    if (node == Entity.Null || edge == Entity.Null) return false;
                    bool added = rule.value == 1;
                    switch (CrosswalkUtils.GetState(_em, node, edge, _leftHandTraffic))
                    {
                        // Nothing to do where the game now builds what the rule asked for.
                        case CrossingState.DefaultOn: return added || CrosswalkUtils.Toggle(_em, node, edge, _leftHandTraffic);
                        case CrossingState.DefaultOff: return !added || CrosswalkUtils.Toggle(_em, node, edge, _leftHandTraffic);
                        case CrossingState.Added: return added;
                        case CrossingState.Banned: return !added;
                    }
                    return false;
                }
                case RuleKind.Speed:
                {
                    if (edge == Entity.Null || !SpeedLimitUtils.IsEligible(_em, edge) || !(rule.speed > 0f)) return false;
                    if (rule.lane == SpeedLimit.kWholeRoad)
                    {
                        SpeedLimitUtils.SetEdge(_em, edge, rule.speed);
                        return true;
                    }
                    if (rule.lane < 0 || LaneConnectorUtils.Signature(_em, edge) != rule.signature) return false;
                    SpeedLimitUtils.SetLane(_em, edge, rule.lane, rule.speed);
                    return true;
                }
                case RuleKind.Parking:
                {
                    RoadSides want = (RoadSides)rule.value & RoadSides.Both;
                    if (edge == Entity.Null || want == RoadSides.None) return false;
                    if ((want & RoadSides.Left) != 0) ParkingRestrictionUtils.Set(_em, edge, RoadSides.Left, true, _parkingScratch);
                    if ((want & RoadSides.Right) != 0) ParkingRestrictionUtils.Set(_em, edge, RoadSides.Right, true, _parkingScratch);
                    return (ParkingRestrictionUtils.Get(_em, edge) & want) == want;
                }
                case RuleKind.Vehicles:
                {
                    VehicleKinds want = (VehicleKinds)rule.value & VehicleKinds.All;
                    if (edge == Entity.Null || want == VehicleKinds.None || rule.lane < 0) return false;
                    if (LaneConnectorUtils.Signature(_em, edge) != rule.signature) return false;
                    for (int i = 0; i < VehicleRestrictionUtils.Kinds.Length; i++)
                    {
                        VehicleKinds kind = VehicleRestrictionUtils.Kinds[i];
                        if ((want & kind) != 0) VehicleRestrictionUtils.Set(_em, edge, rule.lane, kind, true);
                    }
                    return (VehicleRestrictionUtils.Get(_em, edge, rule.lane) & want) == want;
                }
            }
            return false;
        }
    }
}
